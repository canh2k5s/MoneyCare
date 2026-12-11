using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MoneyCare.Data;
using MoneyCare.Services;
using System.Globalization;

namespace MoneyCare.Controllers;
[ResponseCache(NoStore=true, Location=ResponseCacheLocation.None)]
public sealed class NhacNhoController(MoneyCareContext db) : Controller
{
    private async Task<int?> Current(CancellationToken ct)
    {
        var uid=HttpContext.Session.GetInt32("UserId");
        return uid.HasValue && await db.NguoiDung.AnyAsync(x=>x.UserId==uid.Value,ct) ? uid : null;
    }
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        if(await Current(ct) is not int uid) return RedirectToAction("Login","Account");
        ViewBag.Categories=await db.DanhMuc.AsNoTracking().Where(d=>d.UserId==uid && (d.Loai=="Thu"||d.Loai=="Chi")).ToListAsync(ct);
        ViewBag.Schedules=await db.Database.SqlQuery<GiaoDichDinhKyDto>($"SELECT Id,UserId,MaDanhMuc,Ten,SoTien,ChuKy,NgayDenHan,NgayGoc,HoatDong FROM dbo.GiaoDichDinhKy WHERE UserId={uid} ORDER BY NgayDenHan").ToListAsync(ct);
        var notices=await db.Database.SqlQuery<ThongBaoDto>($"SELECT Id,NoiDung,LichId,NgayDenHan,DaDoc,DaXacNhan FROM dbo.ThongBao WHERE UserId={uid} ORDER BY DaXacNhan,DaDoc,Id DESC").ToListAsync(ct);
        return View(notices);
    }
    [HttpPost,ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(string? ten,int maDanhMuc,string? soTien,string? chuKy,DateTime? ngayDenHan,CancellationToken ct)
    {
        if(await Current(ct) is not int uid) return RedirectToAction("Login","Account");
        ten=ten?.Trim();
        if(string.IsNullOrEmpty(ten)||ten.Length>150||!decimal.TryParse(soTien,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var amount)||amount<=0||amount>9999999999999999.99m||decimal.Round(amount,2)!=amount||chuKy is not ("Tuan" or "Thang")||ngayDenHan is null||ngayDenHan.Value.Date<NhacNhoService.Today||ngayDenHan.Value.Year>2100||!await db.DanhMuc.AnyAsync(d=>d.Id==maDanhMuc&&d.UserId==uid&&(d.Loai=="Thu"||d.Loai=="Chi"),ct))
        { TempData["NhacNhoMessage"]="Dữ liệu không hợp lệ. Kiểm tra tên, số tiền, danh mục và ngày đến hạn."; return RedirectToAction(nameof(Index)); }
        var date=ngayDenHan.Value.Date;
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO dbo.GiaoDichDinhKy(UserId,MaDanhMuc,Ten,SoTien,ChuKy,NgayDenHan,NgayGoc) VALUES({uid},{maDanhMuc},{ten},{amount},{chuKy},{date},{date.Day})",ct);
        TempData["NhacNhoMessage"]="Đã tạo lịch định kỳ.";
        return RedirectToAction(nameof(Index));
    }
    [HttpPost,ValidateAntiForgeryToken]
    public async Task<IActionResult> Read(int id,CancellationToken ct)
    {
        if(await Current(ct) is not int uid) return RedirectToAction("Login","Account");
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.ThongBao SET DaDoc=1 WHERE Id={id} AND UserId={uid}",ct);
        return RedirectToAction(nameof(Index));
    }
    [HttpPost,ValidateAntiForgeryToken]
    public async Task<IActionResult> Confirm(int id,CancellationToken ct)
    {
        if(await Current(ct) is not int uid) return RedirectToAction("Login","Account");
        TempData["NhacNhoMessage"]=await new NhacNhoService(db).Confirm(uid,id,ct)?"Đã ghi giao dịch và cập nhật kỳ tiếp theo.":"Không thể xác nhận: thông báo đã xử lý, lịch đã dừng hoặc danh mục không hợp lệ.";
        return RedirectToAction(nameof(Index));
    }
    [HttpPost,ValidateAntiForgeryToken]
    public async Task<IActionResult> Stop(int id,CancellationToken ct)
    {
        if(await Current(ct) is not int uid) return RedirectToAction("Login","Account");
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.GiaoDichDinhKy SET HoatDong=0 WHERE Id={id} AND UserId={uid}",ct);
        return RedirectToAction(nameof(Index));
    }
}
