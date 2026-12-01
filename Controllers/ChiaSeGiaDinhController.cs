using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MoneyCare.Data;
using MoneyCare.Models;
using MoneyCare.Services;

namespace MoneyCare.Controllers;

/// <summary>
/// Quản lý chia sẻ dữ liệu tài chính gia đình có kiểm soát quyền.
/// Nguyên tắc từ chối mặc định: không có bản ghi ChiaSeTaiChinh hoặc CheDo = RiengTu => không xem được dữ liệu người khác.
/// </summary>
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ChiaSeGiaDinhController : Controller
{
    private readonly MoneyCareContext _context;
    private readonly NhomGiaDinhAccessService _accessService;

    public ChiaSeGiaDinhController(MoneyCareContext context, NhomGiaDinhAccessService accessService)
    {
        _context = context;
        _accessService = accessService;
    }

    // Hỗ trợ Session (chuẩn MoneyCare) và cookie Claims.
    // Không bao giờ nhận UserId từ form để xác định người đang đăng nhập.
    private int? GetCurrentUserId()
    {
        try
        {
            foreach (var name in new[] { "UserId", "MaNguoiDung", "NguoiDungId" })
            {
                int? sessionId = HttpContext.Session.GetInt32(name);
                if (sessionId is > 0) return sessionId;
                if (int.TryParse(HttpContext.Session.GetString(name), out int parsed) && parsed > 0)
                    return parsed;
            }
        }
        catch (InvalidOperationException)
        {
            // Ứng dụng không bật Session
        }

        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirst("UserId")?.Value;
        if (int.TryParse(raw, out int claimId) && claimId > 0) return claimId;

        return null;
    }

    private IActionResult Login() => RedirectToAction("Login", "Account");
    private IActionResult Back(int? maNhom = null) => RedirectToAction(nameof(Index), new { maNhom });

    [HttpGet]
    public async Task<IActionResult> Index(int? maNhom = null, CancellationToken ct = default)
    {
        var uid = GetCurrentUserId();
        if (uid is null) return Login();

        var rows = await _context.ThanhVienGiaDinh
            .AsNoTracking()
            .Where(tv => tv.UserId == uid.Value)
            .OrderByDescending(tv => tv.MaNhom)
            .Select(tv => new GiaDinhGroupRow
            {
                MaNhom = tv.MaNhom,
                TenNhom = tv.NhomGiaDinh != null ? tv.NhomGiaDinh.TenNhom : "",
                VaiTro = tv.VaiTro,
                TrangThai = tv.TrangThai,
                NguoiTao = tv.NhomGiaDinh != null && tv.NhomGiaDinh.NguoiTao != null
                    ? tv.NhomGiaDinh.NguoiTao.HoTen
                    : ""
            })
            .ToListAsync(ct);

        var vm = new ChiaSeGiaDinhIndexVm
        {
            UserId = uid.Value,
            DanhSachNhom = rows.Where(x => x.TrangThai == "DaThamGia").ToList(),
            LoiMoi = rows.Where(x => x.TrangThai == "ChoXacNhan").ToList()
        };

        var selected = (maNhom.HasValue ? vm.DanhSachNhom.FirstOrDefault(x => x.MaNhom == maNhom.Value) : null)
            ?? vm.DanhSachNhom.FirstOrDefault();

        if (selected is null) return View(vm);

        var nhom = await _context.NhomGiaDinh
            .AsNoTracking()
            .Where(n => n.MaNhom == selected.MaNhom)
            .Select(n => new { n.MaNhom, n.TenNhom, n.NguoiTaoId })
            .FirstOrDefaultAsync(ct);

        if (nhom is null) return View(vm);

        vm.MaNhom = nhom.MaNhom;
        vm.TenNhom = nhom.TenNhom;
        vm.LaTruongNhom = selected.VaiTro == "TruongNhom" || nhom.NguoiTaoId == uid.Value;

        var chiaSeMap = await _context.ChiaSeTaiChinh
            .AsNoTracking()
            .Where(cs => cs.MaNhom == nhom.MaNhom)
            .ToDictionaryAsync(cs => cs.ChuSoHuuId, cs => new { cs.CheDo, cs.NgayCapNhat }, ct);

        var membersRaw = await _context.ThanhVienGiaDinh
            .AsNoTracking()
            .Where(tv => tv.MaNhom == nhom.MaNhom)
            .OrderByDescending(tv => tv.VaiTro == "TruongNhom")
            .ThenBy(tv => tv.MaThanhVien)
            .Select(tv => new
            {
                tv.UserId,
                HoTen = tv.NguoiDung != null ? tv.NguoiDung.HoTen : "",
                UserName = tv.NguoiDung != null ? tv.NguoiDung.UserName : "",
                tv.VaiTro,
                tv.TrangThai
            })
            .ToListAsync(ct);

        vm.ThanhVien = membersRaw.Select(m =>
        {
            string cheDo = ChiaSeTaiChinh.RiengTu;
            DateTime? ngayCapNhat = null;
            if (m.TrangThai == "DaThamGia" && chiaSeMap.TryGetValue(m.UserId, out var cs))
            {
                cheDo = ChiaSeTaiChinh.LaCheDoHopLe(cs.CheDo) ? cs.CheDo : ChiaSeTaiChinh.RiengTu;
                ngayCapNhat = cs.NgayCapNhat;
            }

            return new GiaDinhMemberRow
            {
                UserId = m.UserId,
                HoTen = m.HoTen,
                UserName = m.UserName,
                VaiTro = m.VaiTro,
                TrangThai = m.TrangThai,
                CheDo = cheDo,
                LaNguoiTao = m.UserId == nhom.NguoiTaoId,
                NgayCapNhat = ngayCapNhat
            };
        }).ToList();

        var me = vm.ThanhVien.FirstOrDefault(x => x.UserId == uid.Value);
        vm.CheDoCuaToi = me?.CheDo ?? ChiaSeTaiChinh.RiengTu;
        vm.NgayCapNhatCuaToi = me?.NgayCapNhat;

        return View(vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> TaoNhom(string? tenNhom, string? moTa, CancellationToken ct = default)
    {
        var uid = GetCurrentUserId();
        if (uid is null) return Login();

        tenNhom = tenNhom?.Trim();
        moTa = string.IsNullOrWhiteSpace(moTa) ? null : moTa.Trim();
        if (string.IsNullOrWhiteSpace(tenNhom) || tenNhom.Length > 100 || moTa?.Length > 255)
        {
            TempData["Error"] = "Tên nhóm từ 1–100 ký tự, mô tả tối đa 255 ký tự.";
            return Back();
        }

        var now = DateTime.Now;
        await using var tx = await _context.Database.BeginTransactionAsync(ct);
        try
        {
            var nhom = new NhomGiaDinh
            {
                TenNhom = tenNhom,
                MoTa = moTa,
                NguoiTaoId = uid.Value,
                NgayTao = now
            };
            _context.NhomGiaDinh.Add(nhom);
            await _context.SaveChangesAsync(ct);

            _context.ThanhVienGiaDinh.Add(new ThanhVienGiaDinh
            {
                MaNhom = nhom.MaNhom,
                UserId = uid.Value,
                VaiTro = "TruongNhom",
                TrangThai = "DaThamGia",
                QuyenChiaSe = ChiaSeTaiChinh.RiengTu,
                NgayMoi = now,
                NgayThamGia = now
            });

            _context.ChiaSeTaiChinh.Add(new ChiaSeTaiChinh
            {
                MaNhom = nhom.MaNhom,
                ChuSoHuuId = uid.Value,
                CheDo = ChiaSeTaiChinh.RiengTu,
                NgayCapNhat = now
            });

            await _context.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            TempData["Success"] = "Đã tạo nhóm gia đình. Mặc định dữ liệu tài chính ở chế độ Riêng tư.";
            return Back(nhom.MaNhom);
        }
        catch
        {
            await tx.RollbackAsync(ct);
            TempData["Error"] = "Không tạo được nhóm. Vui lòng kiểm tra cơ sở dữ liệu.";
            return Back();
        }
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> MoiThanhVien(int maNhom, string? taiKhoan, CancellationToken ct = default)
    {
        var uid = GetCurrentUserId();
        if (uid is null) return Login();

        taiKhoan = taiKhoan?.Trim();
        if (string.IsNullOrWhiteSpace(taiKhoan) || taiKhoan.Length > 150)
        {
            TempData["Error"] = "Vui lòng nhập tên đăng nhập hoặc email hợp lệ.";
            return Back(maNhom);
        }

        var quyen = await _accessService.KiemTraQuyenTruyCapAsync(maNhom, uid.Value, ct);
        if (!quyen.CoQuyenQuanLyThanhVien)
        {
            TempData["Error"] = "Bạn không có quyền mời thành viên vào nhóm này.";
            return Back(maNhom);
        }

        var nguoiDuocMoi = await _context.NguoiDung
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.UserName == taiKhoan || u.Email == taiKhoan, ct);

        if (nguoiDuocMoi is null)
        {
            TempData["Error"] = $"Không tìm thấy tài khoản khớp với \"{taiKhoan}\".";
            return Back(maNhom);
        }

        if (nguoiDuocMoi.UserId == uid.Value)
        {
            TempData["Error"] = "Bạn đã ở trong nhóm này.";
            return Back(maNhom);
        }

        var thanhVienHienTai = await _context.ThanhVienGiaDinh
            .FirstOrDefaultAsync(tv => tv.MaNhom == maNhom && tv.UserId == nguoiDuocMoi.UserId, ct);

        if (thanhVienHienTai != null)
        {
            if (thanhVienHienTai.TrangThai == "DaThamGia")
            {
                TempData["Error"] = $"{nguoiDuocMoi.HoTen} đã là thành viên của nhóm.";
                return Back(maNhom);
            }

            if (thanhVienHienTai.TrangThai == "ChoXacNhan")
            {
                TempData["Error"] = $"Đã gửi lời mời cho {nguoiDuocMoi.HoTen}, đang chờ xác nhận.";
                return Back(maNhom);
            }

            // Cho phép mời lại nếu trước đó đã từ chối; luôn đặt mặc định Riêng tư
            thanhVienHienTai.TrangThai = "ChoXacNhan";
            thanhVienHienTai.VaiTro = "ThanhVien";
            thanhVienHienTai.QuyenChiaSe = ChiaSeTaiChinh.RiengTu;
            thanhVienHienTai.NgayMoi = DateTime.Now;
            thanhVienHienTai.NgayThamGia = null;
        }
        else
        {
            _context.ThanhVienGiaDinh.Add(new ThanhVienGiaDinh
            {
                MaNhom = maNhom,
                UserId = nguoiDuocMoi.UserId,
                VaiTro = "ThanhVien",
                TrangThai = "ChoXacNhan",
                QuyenChiaSe = ChiaSeTaiChinh.RiengTu,
                NgayMoi = DateTime.Now,
                NgayThamGia = null
            });
        }

        await _context.SaveChangesAsync(ct);
        TempData["Success"] = $"Đã gửi lời mời cho {nguoiDuocMoi.HoTen}; chờ thành viên xác nhận.";
        return Back(maNhom);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> TraLoiLoiMoi(int maNhom, bool dongY, CancellationToken ct = default)
    {
        var uid = GetCurrentUserId();
        if (uid is null) return Login();

        var loiMoi = await _context.ThanhVienGiaDinh
            .FirstOrDefaultAsync(tv => tv.MaNhom == maNhom
                && tv.UserId == uid.Value
                && tv.TrangThai == "ChoXacNhan", ct);

        if (loiMoi is null)
        {
            TempData["Error"] = "Lời mời không còn hiệu lực.";
            return Back(maNhom);
        }

        var now = DateTime.Now;
        loiMoi.TrangThai = dongY ? "DaThamGia" : "TuChoi";
        loiMoi.NgayThamGia = dongY ? now : null;
        loiMoi.QuyenChiaSe = ChiaSeTaiChinh.RiengTu;

        if (dongY)
        {
            var cs = await _context.ChiaSeTaiChinh
                .FirstOrDefaultAsync(x => x.MaNhom == maNhom && x.ChuSoHuuId == uid.Value, ct);
            if (cs is null)
            {
                _context.ChiaSeTaiChinh.Add(new ChiaSeTaiChinh
                {
                    MaNhom = maNhom,
                    ChuSoHuuId = uid.Value,
                    CheDo = ChiaSeTaiChinh.RiengTu,
                    NgayCapNhat = now
                });
            }
            else
            {
                cs.CheDo = ChiaSeTaiChinh.RiengTu;
                cs.NgayCapNhat = now;
            }
        }
        else
        {
            await _accessService.XoaQuyenChiaSeAsync(maNhom, uid.Value, ct);
        }

        await _context.SaveChangesAsync(ct);
        TempData["Success"] = dongY
            ? "Đã tham gia nhóm gia đình. Dữ liệu tài chính của bạn mặc định ở chế độ Riêng tư."
            : "Đã từ chối lời mời tham gia nhóm.";
        return Back(dongY ? maNhom : null);
    }

    /// <summary>
    /// Thiết lập hoặc thay đổi quyền chia sẻ dữ liệu tài chính (RiengTu / TongHop / ChiTiet).
    /// Chỉ chủ sở hữu dữ liệu mới có quyền tự thay đổi; trưởng nhóm không thể bật thay.
    /// </summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DoiQuyen(int maNhom, string? cheDo, CancellationToken ct = default)
    {
        var uid = GetCurrentUserId();
        if (uid is null) return Login();

        var (thanhCong, thongBao) = await _accessService.CapNhatQuyenChiaSeAsync(
            maNhom, uid.Value, cheDo ?? string.Empty, ct);

        TempData[thanhCong ? "Success" : "Error"] = thongBao;
        return Back(maNhom);
    }

    /// <summary>
    /// Thu hồi ngay lập tức quyền chia sẻ dữ liệu tài chính (chuyển về RiengTu).
    /// </summary>
    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> ThuHoi(int maNhom, CancellationToken ct = default)
        => DoiQuyen(maNhom, ChiaSeTaiChinh.RiengTu, ct);

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> XoaThanhVien(int maNhom, int thanhVienId, CancellationToken ct = default)
    {
        var uid = GetCurrentUserId();
        if (uid is null) return Login();

        if (uid.Value == thanhVienId)
        {
            TempData["Error"] = "Bạn không thể tự xóa chính mình khỏi nhóm.";
            return Back(maNhom);
        }

        var quyen = await _accessService.KiemTraQuyenTruyCapAsync(maNhom, uid.Value, ct);
        if (!quyen.CoQuyenQuanLyThanhVien)
        {
            TempData["Error"] = "Bạn không có quyền xóa thành viên khỏi nhóm này.";
            return Back(maNhom);
        }

        var nhom = await _context.NhomGiaDinh
            .AsNoTracking()
            .FirstOrDefaultAsync(n => n.MaNhom == maNhom, ct);

        if (nhom is null)
        {
            TempData["Error"] = "Không tìm thấy nhóm gia đình.";
            return Back();
        }

        if (thanhVienId == nhom.NguoiTaoId)
        {
            TempData["Error"] = "Không thể xóa người tạo nhóm khỏi nhóm gia đình.";
            return Back(maNhom);
        }

        var thanhVien = await _context.ThanhVienGiaDinh
            .FirstOrDefaultAsync(tv => tv.MaNhom == maNhom && tv.UserId == thanhVienId, ct);

        if (thanhVien is null)
        {
            TempData["Error"] = "Không tìm thấy thành viên trong nhóm.";
            return Back(maNhom);
        }

        // Nếu không phải người tạo nhóm thì không được xóa trưởng nhóm khác
        if (thanhVien.VaiTro == "TruongNhom" && !quyen.LaNguoiTao)
        {
            TempData["Error"] = "Chỉ người tạo nhóm mới có quyền xóa trưởng nhóm khác.";
            return Back(maNhom);
        }

        // Chỉ xóa bản ghi ChiaSeTaiChinh SAU khi đã xác minh thành viên hợp lệ để xóa
        await _accessService.XoaQuyenChiaSeAsync(maNhom, thanhVienId, ct);
        _context.ThanhVienGiaDinh.Remove(thanhVien);
        await _context.SaveChangesAsync(ct);

        TempData["Success"] = "Đã xóa thành viên và thu hồi toàn bộ quyền chia sẻ liên quan.";
        return Back(maNhom);
    }

    /// <summary>
    /// Xem dữ liệu tài chính được chia sẻ của một thành viên trong nhóm.
    /// Kiểm tra quyền chặt chẽ trước khi truy vấn và hiển thị dữ liệu.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Xem(int maNhom, int chuSoHuuId, CancellationToken ct = default)
    {
        var uid = GetCurrentUserId();
        if (uid is null) return Login();

        var mucQuyen = await _accessService.KiemTraQuyenXemTaiChinhAsync(maNhom, uid.Value, chuSoHuuId, ct);
        if (mucQuyen == MucQuyenXemTaiChinh.KhongDuocPhep)
        {
            Response.StatusCode = StatusCodes.Status403Forbidden;
            return View("KhongCoQuyen", maNhom);
        }

        var nhom = await _context.NhomGiaDinh
            .AsNoTracking()
            .Where(n => n.MaNhom == maNhom)
            .Select(n => new { n.MaNhom, n.TenNhom })
            .FirstOrDefaultAsync(ct);

        var chuSoHuu = await _context.NguoiDung
            .AsNoTracking()
            .Where(u => u.UserId == chuSoHuuId)
            .Select(u => new { u.UserId, u.HoTen })
            .FirstOrDefaultAsync(ct);

        if (nhom is null || chuSoHuu is null)
        {
            Response.StatusCode = StatusCodes.Status403Forbidden;
            return View("KhongCoQuyen", maNhom);
        }

        string cheDoText = mucQuyen == MucQuyenXemTaiChinh.ChiTiet
            ? ChiaSeTaiChinh.ChiTiet
            : ChiaSeTaiChinh.TongHop;

        var vm = new XemChiaSeVm
        {
            MaNhom = nhom.MaNhom,
            TenNhom = nhom.TenNhom,
            ChuSoHuuId = chuSoHuu.UserId,
            ChuSoHuu = chuSoHuu.HoTen,
            LaDuLieuCuaToi = uid.Value == chuSoHuuId,
            CheDo = cheDoText
        };

        // Truy vấn dữ liệu tổng hợp thu nhập và chi tiêu theo tháng (bao gồm cả ThuCong và BankSim)
        var monthlyRaw = await (
            from g in _context.GiaoDich.AsNoTracking()
            join d in _context.DanhMuc.AsNoTracking()
                on new { g.MaDanhMuc, g.UserId } equals new { MaDanhMuc = d.Id, d.UserId }
            where g.UserId == chuSoHuuId
            group new { g.SoTien, d.Loai } by new { g.NgayGiaoDich.Year, g.NgayGiaoDich.Month } into grp
            orderby grp.Key.Year descending, grp.Key.Month descending
            select new
            {
                grp.Key.Year,
                grp.Key.Month,
                TongThu = grp.Sum(x => x.Loai == "Thu" ? x.SoTien : 0m),
                TongChi = grp.Sum(x => x.Loai == "Chi" ? x.SoTien : 0m)
            }
        ).ToListAsync(ct);

        vm.TheoThang = monthlyRaw
            .Select(x => new ChiaSeThongKeThang
            {
                Thang = $"{x.Year:D4}-{x.Month:D2}",
                TongThu = x.TongThu,
                TongChi = x.TongChi
            })
            .ToList();

        vm.TongThu = vm.TheoThang.Sum(x => x.TongThu);
        vm.TongChi = vm.TheoThang.Sum(x => x.TongChi);

        // Chỉ truy vấn giao dịch chi tiết khi được cấp quyền ChiTiet
        if (mucQuyen == MucQuyenXemTaiChinh.ChiTiet)
        {
            // Kiểm tra lại quyền một lần nữa trước khi đọc danh sách giao dịch chi tiết (tránh race condition khi vừa bị thu hồi)
            var kiemTraLai = await _accessService.KiemTraQuyenXemTaiChinhAsync(maNhom, uid.Value, chuSoHuuId, ct);
            if (kiemTraLai == MucQuyenXemTaiChinh.KhongDuocPhep)
            {
                Response.StatusCode = StatusCodes.Status403Forbidden;
                return View("KhongCoQuyen", maNhom);
            }

            if (kiemTraLai == MucQuyenXemTaiChinh.ChiTiet)
            {
                vm.GiaoDich = await (
                    from g in _context.GiaoDich.AsNoTracking()
                    join d in _context.DanhMuc.AsNoTracking()
                        on new { g.MaDanhMuc, g.UserId } equals new { MaDanhMuc = d.Id, d.UserId }
                    where g.UserId == chuSoHuuId
                    orderby g.NgayGiaoDich descending, g.MaGiaoDich descending
                    select new ChiaSeGiaoDich
                    {
                        NgayGiaoDich = g.NgayGiaoDich,
                        DanhMuc = d.Ten,
                        Loai = d.Loai,
                        SoTien = g.SoTien,
                        GhiChu = g.GhiChu
                    }
                ).Take(100).ToListAsync(ct);
            }
            else
            {
                vm.CheDo = ChiaSeTaiChinh.TongHop;
            }
        }

        return View(vm);
    }
}
