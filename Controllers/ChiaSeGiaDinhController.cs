using System.Data;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using MoneyCare.Models;

namespace MoneyCare.Controllers;

/// <summary>
/// Issue #25 - Chia sẻ dữ liệu tài chính gia đình có kiểm soát quyền.
/// Đọc và ghi bằng các câu SQL tham số hóa để KHÔNG sửa DbContext của nhóm.
/// Từ chối mặc định: không có chính sách => không xem được dữ liệu người khác.
/// </summary>
public sealed class ChiaSeGiaDinhController : Controller
{
    private readonly string _connection;
    public ChiaSeGiaDinhController(IConfiguration configuration)
    {
        _connection = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Thiếu ConnectionStrings:DefaultConnection.");
    }

    // Hỗ trợ cả đăng nhập cookie Claims và phiên Session của một số bản MoneyCare.
    // Không bao giờ nhận UserId từ biểu mẫu để xác định người đang đăng nhập.
    private int? UserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirst("UserId")?.Value;
        if (int.TryParse(raw, out int id) && id > 0) return id;
        try
        {
            foreach (var name in new[] { "UserId", "MaNguoiDung", "NguoiDungId" })
            {
                int? sessionId = HttpContext.Session.GetInt32(name);
                if (sessionId is > 0) return sessionId;
                if (int.TryParse(HttpContext.Session.GetString(name), out id) && id > 0) return id;
            }
        }
        catch (InvalidOperationException) { /* Ứng dụng không bật Session */ }
        return null;
    }
    private IActionResult Login() => RedirectToAction("Login", "Account");
    private IActionResult Back(int? maNhom = null) => RedirectToAction(nameof(Index), new { maNhom });

    private static SqlCommand Cmd(SqlConnection conn, string sql, params (string Key, object? Val)[] p)
    {
        var cmd = new SqlCommand(sql, conn);
        foreach (var (key, val) in p) cmd.Parameters.AddWithValue(key, val ?? DBNull.Value);
        return cmd;
    }
    private async Task<List<T>> Read<T>(string sql, Func<SqlDataReader, T> make,
        params (string Key, object? Val)[] p)
    {
        await using var conn = new SqlConnection(_connection);
        await conn.OpenAsync();
        await using var cmd = Cmd(conn, sql, p);
        await using var reader = await cmd.ExecuteReaderAsync();
        var data = new List<T>();
        while (await reader.ReadAsync()) data.Add(make(reader));
        return data;
    }
    private async Task<int> Execute(string sql, params (string Key, object? Val)[] p)
    {
        await using var conn = new SqlConnection(_connection);
        await conn.OpenAsync();
        await using var cmd = Cmd(conn, sql, p);
        return await cmd.ExecuteNonQueryAsync();
    }
    private static string Str(SqlDataReader r, int index) => r.IsDBNull(index) ? "" : r.GetString(index);

    [HttpGet]
    public async Task<IActionResult> Index(int? maNhom = null)
    {
        var id = UserId();
        if (id is null) return Login();
        var rows = await Read(@"
            SELECT n.MaNhom, n.TenNhom, tv.VaiTro, tv.TrangThai, creator.HoTen
            FROM dbo.ThanhVienGiaDinh tv
            JOIN dbo.NhomGiaDinh n ON n.MaNhom=tv.MaNhom
            JOIN dbo.NguoiDung creator ON creator.UserId=n.NguoiTaoId
            WHERE tv.UserId=@u ORDER BY n.MaNhom DESC",
            r => new GiaDinhGroupRow { MaNhom=r.GetInt32(0), TenNhom=Str(r,1),
                VaiTro=Str(r,2), TrangThai=Str(r,3), NguoiTao=Str(r,4) }, ("@u", id.Value));
        var vm = new ChiaSeGiaDinhIndexVm {
            UserId=id.Value,
            DanhSachNhom=rows.Where(x=>x.TrangThai=="DaThamGia").ToList(),
            LoiMoi=rows.Where(x=>x.TrangThai=="ChoXacNhan").ToList()
        };
        var selected = vm.DanhSachNhom.FirstOrDefault(x=>x.MaNhom==maNhom)
            ?? vm.DanhSachNhom.FirstOrDefault();
        if (selected is null) return View(vm);
        vm.MaNhom=selected.MaNhom;
        vm.TenNhom=selected.TenNhom;
        vm.LaTruongNhom=selected.VaiTro=="TruongNhom";
        vm.ThanhVien=await Read(@"
            SELECT tv.UserId, u.HoTen, u.UserName, tv.VaiTro, tv.TrangThai,
                   CASE WHEN tv.TrangThai=N'DaThamGia' THEN COALESCE(cs.CheDo,N'RiengTu')
                        ELSE N'RiengTu' END AS CheDo
            FROM dbo.ThanhVienGiaDinh tv
            JOIN dbo.NguoiDung u ON u.UserId=tv.UserId
            LEFT JOIN dbo.ChiaSeTaiChinh cs ON cs.MaNhom=tv.MaNhom AND cs.ChuSoHuuId=tv.UserId
            WHERE tv.MaNhom=@g ORDER BY tv.MaThanhVien",
            r=>new GiaDinhMemberRow {UserId=r.GetInt32(0),HoTen=Str(r,1),UserName=Str(r,2),
                VaiTro=Str(r,3),TrangThai=Str(r,4),CheDo=Str(r,5)}, ("@g",selected.MaNhom));
        vm.CheDoCuaToi=vm.ThanhVien.FirstOrDefault(x=>x.UserId==id.Value)?.CheDo ?? "RiengTu";
        return View(vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> TaoNhom(string? tenNhom, string? moTa)
    {
        var uid=UserId(); if(uid is null) return Login();
        tenNhom=tenNhom?.Trim(); moTa=moTa?.Trim();
        if(string.IsNullOrWhiteSpace(tenNhom) || tenNhom.Length>100 || moTa?.Length>255)
        { TempData["Error"]="Tên nhóm 1–100 ký tự, mô tả tối đa 255 ký tự.";return Back(); }
        await using var conn=new SqlConnection(_connection);
        await conn.OpenAsync();
        using var tx=(SqlTransaction)await conn.BeginTransactionAsync();
        try
        {
            await using var create=Cmd(conn,@"
                INSERT dbo.NhomGiaDinh(TenNhom,MoTa,NguoiTaoId,NgayTao)
                OUTPUT INSERTED.MaNhom VALUES(@name,@desc,@me,SYSDATETIME())",
                ("@name",tenNhom),("@desc",moTa),("@me",uid.Value));
            create.Transaction=tx;
            var groupId=Convert.ToInt32(await create.ExecuteScalarAsync());
            await using var member=Cmd(conn,@"
                INSERT dbo.ThanhVienGiaDinh
                (MaNhom,UserId,VaiTro,TrangThai,QuyenChiaSe,NgayMoi,NgayThamGia)
                VALUES(@g,@me,N'TruongNhom',N'DaThamGia',N'RiengTu',SYSDATETIME(),SYSDATETIME())",
                ("@g",groupId),("@me",uid.Value));
            member.Transaction=tx;
            await member.ExecuteNonQueryAsync();
            await tx.CommitAsync();
            TempData["Success"]="Đã tạo nhóm. Mặc định chưa chia sẻ dữ liệu.";
            return Back(groupId);
        }
        catch(SqlException)
        {
            await tx.RollbackAsync();
            TempData["Error"]="Không tạo được nhóm. Hãy kiểm tra cơ sở dữ liệu.";
            return Back();
        }
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> MoiThanhVien(int maNhom, string? taiKhoan)
    {
        var uid=UserId(); if(uid is null) return Login();
        taiKhoan=taiKhoan?.Trim();
        if(string.IsNullOrWhiteSpace(taiKhoan) || taiKhoan.Length>150)
        {TempData["Error"]="Nhập tên đăng nhập hoặc email hợp lệ.";return Back(maNhom);}
        const string canInvite=@"EXISTS(SELECT 1 FROM dbo.ThanhVienGiaDinh leader
                    WHERE leader.MaNhom=@g AND leader.UserId=@me
                      AND leader.VaiTro=N'TruongNhom' AND leader.TrangThai=N'DaThamGia')";
        var sql=@"
            INSERT dbo.ThanhVienGiaDinh
            (MaNhom,UserId,VaiTro,TrangThai,QuyenChiaSe,NgayMoi,NgayThamGia)
            SELECT @g,u.UserId,N'ThanhVien',N'ChoXacNhan',N'RiengTu',SYSDATETIME(),NULL
            FROM dbo.NguoiDung u WHERE (u.UserName=@account OR u.Email=@account)
              AND u.UserId<>@me AND "+canInvite+@"
              AND NOT EXISTS(SELECT 1 FROM dbo.ThanhVienGiaDinh m
                             WHERE m.MaNhom=@g AND m.UserId=u.UserId);";
        try
        {
            int rows=await Execute(sql,("@g",maNhom),("@me",uid.Value),("@account",taiKhoan));
            TempData[rows>0?"Success":"Error"]=rows>0?"Đã gửi lời mời; chờ thành viên xác nhận.":
                "Không thể mời: không có quyền, không tìm thấy tài khoản hoặc đã là thành viên.";
        }
        catch(SqlException) {TempData["Error"]="Không gửi được lời mời; kiểm tra ràng buộc dữ liệu.";}
        return Back(maNhom);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> TraLoiLoiMoi(int maNhom, bool dongY)
    {
        var uid=UserId(); if(uid is null)return Login();
        var status=dongY?"DaThamGia":"TuChoi";
        var affected=await Execute(@"
            UPDATE dbo.ThanhVienGiaDinh
            SET TrangThai=@status, NgayThamGia=CASE WHEN @agree=1 THEN SYSDATETIME() ELSE NULL END,
                QuyenChiaSe=N'RiengTu'
            WHERE MaNhom=@g AND UserId=@me AND TrangThai=N'ChoXacNhan'",
            ("@status",status),("@agree",dongY),("@g",maNhom),("@me",uid.Value));
        TempData[affected>0?"Success":"Error"]=affected>0?"Đã xử lý lời mời.":"Lời mời không còn hiệu lực.";
        return Back(maNhom);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DoiQuyen(int maNhom, string? cheDo)
    {
        var uid=UserId(); if(uid is null)return Login();
        if(cheDo is not ("RiengTu" or "TongHop" or "ChiTiet"))
        {TempData["Error"]="Chế độ chia sẻ không hợp lệ.";return Back(maNhom);}
        await using var conn=new SqlConnection(_connection);
        await conn.OpenAsync();
        using var tx=(SqlTransaction)await conn.BeginTransactionAsync(IsolationLevel.Serializable);
        try
        {
            // Quyền chỉ được chỉnh bởi chủ dữ liệu đang ở nhóm. Nhóm trưởng không được tự mở dữ liệu của người khác.
            await using var upsert=Cmd(conn,@"
                IF EXISTS(SELECT 1 FROM dbo.ThanhVienGiaDinh WITH(UPDLOCK,HOLDLOCK)
                          WHERE MaNhom=@g AND UserId=@me AND TrangThai=N'DaThamGia')
                BEGIN
                  UPDATE dbo.ChiaSeTaiChinh SET CheDo=@mode,NgayCapNhat=SYSDATETIME()
                  WHERE MaNhom=@g AND ChuSoHuuId=@me;
                  IF @@ROWCOUNT=0
                    INSERT dbo.ChiaSeTaiChinh(MaNhom,ChuSoHuuId,CheDo,NgayCapNhat)
                    VALUES(@g,@me,@mode,SYSDATETIME());
                  UPDATE dbo.ThanhVienGiaDinh SET QuyenChiaSe=@mode
                  WHERE MaNhom=@g AND UserId=@me;
                  SELECT 1;
                END
                ELSE SELECT 0;",
                ("@g",maNhom),("@me",uid.Value),("@mode",cheDo));
            upsert.Transaction=tx;
            int updated=Convert.ToInt32(await upsert.ExecuteScalarAsync());
            await tx.CommitAsync();
            TempData[updated==1?"Success":"Error"]=updated==1?"Đã cập nhật quyền chia sẻ dữ liệu của bạn.":"Bạn không phải thành viên đã tham gia.";
        }
        catch(SqlException)
        { await tx.RollbackAsync(); TempData["Error"]="Không lưu được quyền chia sẻ."; }
        return Back(maNhom);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> ThuHoi(int maNhom) => DoiQuyen(maNhom,"RiengTu");

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> XoaThanhVien(int maNhom,int thanhVienId)
    {
        var uid=UserId(); if(uid is null)return Login();
        if(uid.Value==thanhVienId) {TempData["Error"]="Trưởng nhóm không thể tự xóa chính mình.";return Back(maNhom);}
        await using var conn=new SqlConnection(_connection);
        await conn.OpenAsync();
        using var tx=(SqlTransaction)await conn.BeginTransactionAsync();
        try
        {
            await using var cmd=Cmd(conn,@"
              IF EXISTS(SELECT 1 FROM dbo.ThanhVienGiaDinh
                        WHERE MaNhom=@g AND UserId=@me AND VaiTro=N'TruongNhom'
                          AND TrangThai=N'DaThamGia')
              BEGIN
                DELETE FROM dbo.ChiaSeTaiChinh WHERE MaNhom=@g AND ChuSoHuuId=@target;
                DELETE FROM dbo.ThanhVienGiaDinh WHERE MaNhom=@g AND UserId=@target
                  AND VaiTro<>N'TruongNhom';
                SELECT @@ROWCOUNT;
              END
              ELSE SELECT 0;",
              ("@g",maNhom),("@me",uid.Value),("@target",thanhVienId));
            cmd.Transaction=tx;
            int affected=Convert.ToInt32(await cmd.ExecuteScalarAsync());
            await tx.CommitAsync();
            TempData[affected>0?"Success":"Error"]=affected>0?"Đã xóa thành viên và thu hồi quyền truy cập.":"Không có quyền xóa thành viên.";
        }
        catch(SqlException) {await tx.RollbackAsync();TempData["Error"]="Không thể xóa thành viên.";}
        return Back(maNhom);
    }

    [HttpGet]
    public async Task<IActionResult> Xem(int maNhom,int chuSoHuuId)
    {
        var uid=UserId(); if(uid is null)return Login();
        // Hai bên phải là thành viên được chấp nhận. Dữ liệu người khác chỉ hiện khi CHÍNH
        // chủ tài khoản đã ghi rõ TongHop hoặc ChiTiet trong bảng ChiaSeTaiChinh.
        var policies=await Read(@"
            SELECT n.TenNhom,u.HoTen,
            CASE WHEN @viewer=@owner THEN N'ChiTiet' ELSE cs.CheDo END
            FROM dbo.NhomGiaDinh n
            JOIN dbo.ThanhVienGiaDinh receiver ON receiver.MaNhom=n.MaNhom
              AND receiver.UserId=@viewer AND receiver.TrangThai=N'DaThamGia'
            JOIN dbo.ThanhVienGiaDinh sharer ON sharer.MaNhom=n.MaNhom
              AND sharer.UserId=@owner AND sharer.TrangThai=N'DaThamGia'
            JOIN dbo.NguoiDung u ON u.UserId=sharer.UserId
            LEFT JOIN dbo.ChiaSeTaiChinh cs ON cs.MaNhom=n.MaNhom AND cs.ChuSoHuuId=@owner
            WHERE n.MaNhom=@g AND (@viewer=@owner OR cs.CheDo IN (N'TongHop',N'ChiTiet'))",
            r=>new {Nhom=Str(r,0),Owner=Str(r,1),Mode=Str(r,2)},
            ("@viewer",uid.Value),("@owner",chuSoHuuId),("@g",maNhom));
        if(policies.Count==0)return StatusCode(403, "Bạn không được phép xem dữ liệu tài chính này.");
        var policy=policies[0];
        var vm=new XemChiaSeVm {MaNhom=maNhom,TenNhom=policy.Nhom,ChuSoHuu=policy.Owner,CheDo=policy.Mode};
        const string permission=@"(@viewer=@owner OR EXISTS(
           SELECT 1 FROM dbo.ChiaSeTaiChinh cs
           JOIN dbo.ThanhVienGiaDinh a ON a.MaNhom=cs.MaNhom AND a.UserId=cs.ChuSoHuuId
           JOIN dbo.ThanhVienGiaDinh b ON b.MaNhom=cs.MaNhom AND b.UserId=@viewer
           WHERE cs.MaNhom=@g AND cs.ChuSoHuuId=@owner
           AND cs.CheDo IN (N'TongHop',N'ChiTiet')
           AND a.TrangThai=N'DaThamGia' AND b.TrangThai=N'DaThamGia'))";
        var monthly=await Read(@"
           SELECT CONVERT(char(7),g.NgayGiaoDich,120),
             COALESCE(SUM(CASE WHEN d.Loai=N'Thu' THEN g.SoTien ELSE 0 END),0),
             COALESCE(SUM(CASE WHEN d.Loai=N'Chi' THEN g.SoTien ELSE 0 END),0)
           FROM dbo.GiaoDich g JOIN dbo.DanhMuc d ON d.MaDanhMuc=g.MaDanhMuc AND d.UserId=g.UserId
           WHERE g.UserId=@owner AND g.NguonGiaoDich=N'ThuCong' AND "+permission+@"
           GROUP BY CONVERT(char(7),g.NgayGiaoDich,120)
           ORDER BY CONVERT(char(7),g.NgayGiaoDich,120) DESC",
           r=>new ChiaSeThongKeThang{Thang=Str(r,0),TongThu=r.GetDecimal(1),TongChi=r.GetDecimal(2)},
           ("@viewer",uid.Value),("@owner",chuSoHuuId),("@g",maNhom));
        vm.TheoThang=monthly;
        vm.TongThu=monthly.Sum(x=>x.TongThu);
        vm.TongChi=monthly.Sum(x=>x.TongChi);
        if(policy.Mode=="ChiTiet")
        {
            // Kiểm tra lại quyền TRONG truy vấn chi tiết, đề phòng quyền vừa bị thu hồi.
            const string detailedPermission=@"(@viewer=@owner OR EXISTS(
               SELECT 1 FROM dbo.ChiaSeTaiChinh cs
               JOIN dbo.ThanhVienGiaDinh a ON a.MaNhom=cs.MaNhom AND a.UserId=cs.ChuSoHuuId
               JOIN dbo.ThanhVienGiaDinh b ON b.MaNhom=cs.MaNhom AND b.UserId=@viewer
               WHERE cs.MaNhom=@g AND cs.ChuSoHuuId=@owner AND cs.CheDo=N'ChiTiet'
               AND a.TrangThai=N'DaThamGia' AND b.TrangThai=N'DaThamGia'))";
            vm.GiaoDich=await Read(@"
               SELECT TOP (100) g.NgayGiaoDich,d.TenDanhMuc,d.Loai,g.SoTien,g.GhiChu
               FROM dbo.GiaoDich g JOIN dbo.DanhMuc d ON d.MaDanhMuc=g.MaDanhMuc AND d.UserId=g.UserId
               WHERE g.UserId=@owner AND g.NguonGiaoDich=N'ThuCong' AND "+detailedPermission+@"
               ORDER BY g.NgayGiaoDich DESC,g.MaGiaoDich DESC",
               r=>new ChiaSeGiaoDich{NgayGiaoDich=r.GetDateTime(0),DanhMuc=Str(r,1),Loai=Str(r,2),
                       SoTien=r.GetDecimal(3),GhiChu=r.IsDBNull(4)?null:r.GetString(4)},
               ("@viewer",uid.Value),("@owner",chuSoHuuId),("@g",maNhom));
        }
        return View(vm);
    }
}
