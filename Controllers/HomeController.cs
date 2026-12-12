using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MoneyCare.Data;
using MoneyCare.Models;

namespace MoneyCare.Controllers
{
    public class HomeController : Controller
    {
        private readonly MoneyCareContext _context;

        public HomeController(MoneyCareContext context)
        {
            _context = context;
        }

        public async Task<IActionResult> Index()
        {
            var now = DateTime.Today;
            var userId = HttpContext.Session.GetInt32("UserId");

            var model = new DashboardViewModel
            {
                DaDangNhap = userId.HasValue,
                TenNguoiDung = HttpContext.Session.GetString("HoTen") ?? "",
                Thang = now.Month,
                Nam = now.Year
            };

            // Nếu chưa đăng nhập, trả trang giới thiệu (không có dữ liệu)
            if (!userId.HasValue)
                return View(model);

            int uid = userId.Value;
            var bankBalances = await _context.TaiKhoanNganHangLienKet
                .AsNoTracking()
                .Where(account => account.UserId == uid && account.TrangThai == "Connected")
                .Select(account => new
                {
                    account.SoDuKhaDung,
                    account.CapNhatSoDuUtc
                })
                .ToListAsync();
            if (bankBalances.Count > 0)
            {
                model.SoDuBankSim = bankBalances.Sum(account => account.SoDuKhaDung);
                model.CapNhatSoDuBankSimUtc = bankBalances.Max(account => account.CapNhatSoDuUtc);
            }

            var fromDate = new DateTime(now.Year, now.Month, 1);
            var toDate = fromDate.AddMonths(1);

            // ── 1. Lấy tất cả giao dịch kèm loại danh mục trong 1 query ──
            var tatCaGiaoDich = await (
                from g in _context.GiaoDich.AsNoTracking()
                join d in _context.DanhMuc.AsNoTracking() on g.MaDanhMuc equals d.Id
                where g.UserId == uid && d.UserId == uid
                select new
                {
                    g.MaGiaoDich,
                    g.SoTien,
                    g.NgayGiaoDich,
                    g.GhiChu,
                    g.MaDanhMuc,
                    TenDanhMuc = d.Ten,
                    d.Loai,
                    d.Icon
                }
            ).ToListAsync();

            // Tổng thu / chi toàn bộ thời gian
            model.TongThu = tatCaGiaoDich.Where(x => x.Loai == "Thu").Sum(x => x.SoTien);
            model.TongChi = tatCaGiaoDich.Where(x => x.Loai == "Chi").Sum(x => x.SoTien);

            // Tổng thu / chi tháng hiện tại
            var gdThang = tatCaGiaoDich.Where(x => x.NgayGiaoDich >= fromDate && x.NgayGiaoDich < toDate).ToList();
            model.TongThuThang = gdThang.Where(x => x.Loai == "Thu").Sum(x => x.SoTien);
            model.TongChiThang = gdThang.Where(x => x.Loai == "Chi").Sum(x => x.SoTien);

            // ── 2. Tiền tiết kiệm ──
            model.TienTietKiem = await _context.MucTieuTietKiem.AsNoTracking()
                .Where(x => x.UserId == uid)
                .SumAsync(x => (decimal?)x.SoTienHienTai) ?? 0;

            // ── 3. Chi tiêu theo danh mục tháng hiện tại (biểu đồ tròn) ──
            model.ChiTheoLoai = gdThang
                .Where(x => x.Loai == "Chi")
                .GroupBy(x => new { x.MaDanhMuc, x.TenDanhMuc })
                .Select(g => new ChiTheoLoaiDashboard
                {
                    TenDanhMuc = g.Key.TenDanhMuc,
                    SoTien = g.Sum(x => x.SoTien)
                })
                .OrderByDescending(x => x.SoTien)
                .ToList();

            // ── 4. Ngân sách tháng hiện tại ──
            var budgets = await (
                from n in _context.NganSach.AsNoTracking()
                join d in _context.DanhMuc.AsNoTracking() on n.MaDanhMuc equals d.Id
                where n.UserId == uid && d.UserId == uid && d.Loai == "Chi"
                      && n.Thang == (byte)now.Month && n.Nam == (short)now.Year
                orderby d.Ten
                select new { d.Ten, d.Icon, n.HanMuc, n.MaDanhMuc }
            ).ToListAsync();

            var chiTheoMaDanhMuc = gdThang
                .Where(x => x.Loai == "Chi")
                .GroupBy(x => x.MaDanhMuc)
                .ToDictionary(g => g.Key, g => g.Sum(x => x.SoTien));

            model.NganSachThang = budgets.Select(b => new NganSachDashboard
            {
                TenDanhMuc = b.Ten,
                Icon = b.Icon,
                HanMuc = b.HanMuc,
                DaChi = chiTheoMaDanhMuc.GetValueOrDefault(b.MaDanhMuc)
            }).ToList();

            // ── 5. Mục tiêu tiết kiệm (tối đa 4) ──
            model.MucTieu = await _context.MucTieuTietKiem.AsNoTracking()
                .Where(x => x.UserId == uid && x.TrangThai != "Huy")
                .OrderByDescending(x => x.MaMucTieu)
                .Take(4)
                .Select(x => new MucTieuDashboard
                {
                    TenMucTieu = x.TenMucTieu,
                    SoTienMucTieu = x.SoTienMucTieu,
                    SoTienHienTai = x.SoTienHienTai,
                    TrangThai = x.TrangThai
                }).ToListAsync();

            // ── 6. Giao dịch gần đây (10 giao dịch mới nhất) ──
            model.GiaoDichGanDay = tatCaGiaoDich
                .OrderByDescending(x => x.NgayGiaoDich)
                .ThenByDescending(x => x.MaGiaoDich)
                .Take(10)
                .Select(x => new GiaoDichGanDay
                {
                    TenDanhMuc = x.TenDanhMuc,
                    Icon = x.Icon,
                    Loai = x.Loai,
                    SoTien = x.SoTien,
                    NgayGiaoDich = x.NgayGiaoDich,
                    GhiChu = x.GhiChu
                }).ToList();

            // ── 7. Biểu đồ cột 6 tháng gần nhất ──
            var sixMonthsAgo = new DateTime(now.Year, now.Month, 1).AddMonths(-5);
            var gd6Thang = tatCaGiaoDich
                .Where(x => x.NgayGiaoDich >= sixMonthsAgo && x.NgayGiaoDich < toDate)
                .ToList();

            for (int i = 5; i >= 0; i--)
            {
                var md = now.AddMonths(-i);
                var ms = new DateTime(md.Year, md.Month, 1);
                var me = ms.AddMonths(1);

                model.BieuDoNhan.Add($"T{md.Month}/{md.Year % 100}");

                var gdMonth = gd6Thang.Where(x => x.NgayGiaoDich >= ms && x.NgayGiaoDich < me);
                model.BieuDoThu.Add(gdMonth.Where(x => x.Loai == "Thu").Sum(x => x.SoTien));
                model.BieuDoChi.Add(gdMonth.Where(x => x.Loai == "Chi").Sum(x => x.SoTien));
            }

            return View(model);
        }

        public IActionResult GiaoDich()
        {
            return RedirectToAction("Index", "GiaoDich");
        }

        public IActionResult NganSach()
        {
            return RedirectToAction("Index", "NganSach");
        }

        public IActionResult TietKiem() => RedirectToAction("Index", "TietKiem");

        public IActionResult Privacy() => View();
    }
}
