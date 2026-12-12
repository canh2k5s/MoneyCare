
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MoneyCare.Data;
using MoneyCare.Models;
using MoneyCare.Services;

namespace MoneyCare.Controllers
{
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public class GiaDinhDashboardController : Controller
    {
        private readonly MoneyCareContext _context;
        private readonly NhomGiaDinhAccessService _accessService;

        public GiaDinhDashboardController(
            MoneyCareContext context,
            NhomGiaDinhAccessService accessService)
        {
            _context = context;
            _accessService = accessService;
        }

        public async Task<IActionResult> Index(
            int maNhom,
            int? thang,
            int? nam,
            CancellationToken ct)
        {
            int? userId = HttpContext.Session.GetInt32("UserId");

            if (userId == null)
                return RedirectToAction("Login", "Account");

            // 1. Kiểm tra quyền truy cập nhóm
            var quyenNhom = await _accessService.KiemTraQuyenTruyCapAsync(
                maNhom, userId.Value, ct);

            if (!quyenNhom.CoQuyenXemNhom)
                return Forbid();

            // 2. Lấy thông tin nhóm
            var nhom = await _context.NhomGiaDinh
                .AsNoTracking()
                .Where(n => n.MaNhom == maNhom)
                .Select(n => new
                {
                    n.MaNhom,
                    n.TenNhom,
                    n.NguoiTaoId
                })
                .FirstOrDefaultAsync(ct);

            if (nhom == null)
                return NotFound();

            int thangXem = thang ?? DateTime.Now.Month;
            int namXem = nam ?? DateTime.Now.Year;

            if (thangXem < 1 || thangXem > 12 || namXem < 2000 || namXem > 2100)
                return BadRequest("Tháng hoặc năm không hợp lệ.");

            // 3. Lấy thành viên đã tham gia và người tạo nhóm
            var thanhVienIds = await _context.ThanhVienGiaDinh
                .AsNoTracking()
                .Where(tv => tv.MaNhom == maNhom && tv.TrangThai == "DaThamGia")
                .Select(tv => tv.UserId)
                .ToListAsync(ct);

            var tatCaUserIds = thanhVienIds
                .Append(nhom.NguoiTaoId)
                .Distinct()
                .ToList();

            // 4. Kiểm tra quyền chia sẻ của từng thành viên
            var userDuocTongHop = new List<int>();
            var userDuocXemChiTiet = new List<int>();

            foreach (int targetUserId in tatCaUserIds)
            {
                var mucQuyen = await _accessService.KiemTraQuyenXemTaiChinhAsync(
                    maNhom,
                    userId.Value,
                    targetUserId,
                    ct);

                if (mucQuyen == MucQuyenXemTaiChinh.ChiTiet)
                {
                    userDuocTongHop.Add(targetUserId);
                    userDuocXemChiTiet.Add(targetUserId);
                }
                else if (mucQuyen == MucQuyenXemTaiChinh.TongHop)
                {
                    userDuocTongHop.Add(targetUserId);
                }
            }

            // 5. Chỉ lấy giao dịch của những người được phép chia sẻ
            var giaoDich = await (
                from g in _context.GiaoDich.AsNoTracking()
                join d in _context.DanhMuc.AsNoTracking()
                    on new { g.MaDanhMuc, g.UserId }
                    equals new { MaDanhMuc = d.Id, d.UserId }
                join u in _context.NguoiDung.AsNoTracking()
                    on g.UserId equals u.UserId
                where userDuocTongHop.Contains(g.UserId)
                select new
                {
                    g.UserId,
                    TenNguoiDung = u.UserName,
                    TenDanhMuc = d.Ten,
                    Loai = d.Loai,
                    g.SoTien,
                    g.NgayGiaoDich,
                    g.GhiChu
                }
            ).ToListAsync(ct);

            // 6. Tổng thu, tổng chi và số dư toàn nhóm
            var model = new GiaDinhDashboardViewModel
            {
                MaNhom = nhom.MaNhom,
                TenNhom = nhom.TenNhom,
                ThangDangXem = thangXem,
                NamDangXem = namXem,

                TongThu = giaoDich
                    .Where(g => g.Loai == "Thu")
                    .Sum(g => g.SoTien),

                TongChi = giaoDich
                    .Where(g => g.Loai == "Chi")
                    .Sum(g => g.SoTien),

                SoThanhVienDuocTongHop = userDuocTongHop.Count,
                SoThanhVienChiTiet = userDuocXemChiTiet.Count
            };

            // 7. Thu chi của tháng đang chọn
            var giaoDichTrongThang = giaoDich.Where(g =>
                g.NgayGiaoDich.Month == thangXem &&
                g.NgayGiaoDich.Year == namXem);

            model.ThuThang = giaoDichTrongThang
                .Where(g => g.Loai == "Thu")
                .Sum(g => g.SoTien);

            model.ChiThang = giaoDichTrongThang
                .Where(g => g.Loai == "Chi")
                .Sum(g => g.SoTien);

            // 8. Thống kê thu chi 6 tháng gần nhất
            var thangDau = new DateTime(DateTime.Now.Year, DateTime.Now.Month, 1)
                .AddMonths(-5);

            for (int i = 0; i < 6; i++)
            {
                var mocThang = thangDau.AddMonths(i);

                var giaoDichThang = giaoDich.Where(g =>
                    g.NgayGiaoDich.Month == mocThang.Month &&
                    g.NgayGiaoDich.Year == mocThang.Year);

                model.ThongKeThang.Add(new ThongKeThangViewModel
                {
                    Thang = $"T{mocThang.Month}/{mocThang.Year}",
                    TongThu = giaoDichThang
                        .Where(g => g.Loai == "Thu")
                        .Sum(g => g.SoTien),
                    TongChi = giaoDichThang
                        .Where(g => g.Loai == "Chi")
                        .Sum(g => g.SoTien)
                });
            }

            // 9. Chi tiêu theo danh mục của tháng đang chọn
            model.ChiTheoDanhMuc = giaoDichTrongThang
                .Where(g => g.Loai == "Chi")
                .GroupBy(g => g.TenDanhMuc)
                .Select(g => new ThongKeDanhMucViewModel
                {
                    TenDanhMuc = g.Key,
                    SoTien = g.Sum(x => x.SoTien)
                })
                .OrderByDescending(g => g.SoTien)
                .ToList();

            // 10. Chỉ hiển thị giao dịch của thành viên có quyền ChiTiet
            model.GiaoDichGanDay = giaoDich
                .Where(g => userDuocXemChiTiet.Contains(g.UserId))
                .OrderByDescending(g => g.NgayGiaoDich)
                .Take(20)
                .Select(g => new GiaoDichDashboardViewModel
                {
                    TenNguoiDung = g.TenNguoiDung,
                    TenDanhMuc = g.TenDanhMuc,
                    Loai = g.Loai,
                    SoTien = g.SoTien,
                    NgayGiaoDich = g.NgayGiaoDich,
                    GhiChu = g.GhiChu
                })
                .ToList();

            return View(model);
        }
    }
}
