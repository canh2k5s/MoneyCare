using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MoneyCare.Data;
using MoneyCare.Models;
using MoneyCare.Services;

namespace MoneyCare.Controllers
{
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public class NhomGiaDinhController : Controller
    {
        private readonly MoneyCareContext _context;
        private readonly NhomGiaDinhAccessService _accessService;

        public NhomGiaDinhController(MoneyCareContext context, NhomGiaDinhAccessService accessService)
        {
            _context = context;
            _accessService = accessService;
        }

        private int? GetCurrentUserId()
        {
            return HttpContext.Session.GetInt32("UserId");
        }

        // GET: /NhomGiaDinh
        [HttpGet]
        public async Task<IActionResult> Index(CancellationToken ct = default)
        {
            int? userId = GetCurrentUserId();
            if (userId == null)
                return RedirectToAction("Login", "Account");

            var danhSachNhom = await _context.NhomGiaDinh
                .AsNoTracking()
                .Include(n => n.NguoiTao)
                .Include(n => n.ThanhVienGiaDinhs)
                .Where(n => n.NguoiTaoId == userId.Value ||
                            n.ThanhVienGiaDinhs!.Any(tv => tv.UserId == userId.Value && tv.TrangThai == "DaThamGia"))
                .OrderByDescending(n => n.NgayTao)
                .ToListAsync(ct);

            var loiMoiChoXacNhan = await _context.ThanhVienGiaDinh
                .AsNoTracking()
                .Include(tv => tv.NhomGiaDinh)
                    .ThenInclude(n => n!.NguoiTao)
                .Where(tv => tv.UserId == userId.Value && tv.TrangThai == "ChoXacNhan")
                .OrderByDescending(tv => tv.NgayMoi)
                .ToListAsync(ct);

            ViewBag.CurrentUserId = userId.Value;
            ViewBag.LoiMoiChoXacNhan = loiMoiChoXacNhan;
            return View(danhSachNhom);
        }

        // GET: /NhomGiaDinh/Create
        [HttpGet]
        public IActionResult Create()
        {
            if (GetCurrentUserId() == null)
                return RedirectToAction("Login", "Account");

            return View(new NhomGiaDinh());
        }

        // POST: /NhomGiaDinh/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(NhomGiaDinh model, CancellationToken ct = default)
        {
            int? userId = GetCurrentUserId();
            if (userId == null)
                return RedirectToAction("Login", "Account");

            model.TenNhom = (model.TenNhom ?? string.Empty).Trim();
            model.MoTa = string.IsNullOrWhiteSpace(model.MoTa) ? null : model.MoTa.Trim();

            ModelState.Remove(nameof(NhomGiaDinh.NguoiTaoId));
            ModelState.Remove(nameof(NhomGiaDinh.NguoiTao));
            ModelState.Remove(nameof(NhomGiaDinh.ThanhVienGiaDinhs));

            if (string.IsNullOrWhiteSpace(model.TenNhom))
            {
                ModelState.AddModelError(nameof(NhomGiaDinh.TenNhom), "Vui lòng nhập tên nhóm gia đình.");
            }
            else if (model.TenNhom.Length > 100)
            {
                ModelState.AddModelError(nameof(NhomGiaDinh.TenNhom), "Tên nhóm không được vượt quá 100 ký tự.");
            }

            if (model.MoTa != null && model.MoTa.Length > 255)
            {
                ModelState.AddModelError(nameof(NhomGiaDinh.MoTa), "Mô tả không được vượt quá 255 ký tự.");
            }

            if (!ModelState.IsValid)
                return View(model);

            DateTime now = DateTime.Now;
            var nhomMoi = new NhomGiaDinh
            {
                TenNhom = model.TenNhom,
                MoTa = model.MoTa,
                NguoiTaoId = userId.Value,
                NgayTao = now
            };

            await using var transaction = await _context.Database.BeginTransactionAsync(ct);
            try
            {
                _context.NhomGiaDinh.Add(nhomMoi);
                await _context.SaveChangesAsync(ct);

                var truongNhom = new ThanhVienGiaDinh
                {
                    MaNhom = nhomMoi.MaNhom,
                    UserId = userId.Value,
                    VaiTro = "TruongNhom",
                    TrangThai = "DaThamGia",
                    QuyenChiaSe = ChiaSeTaiChinh.RiengTu,
                    NgayMoi = now,
                    NgayThamGia = now
                };

                _context.ThanhVienGiaDinh.Add(truongNhom);
                _context.ChiaSeTaiChinh.Add(new ChiaSeTaiChinh
                {
                    MaNhom = nhomMoi.MaNhom,
                    ChuSoHuuId = userId.Value,
                    CheDo = ChiaSeTaiChinh.RiengTu,
                    NgayCapNhat = now
                });
                await _context.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
            }
            catch
            {
                await transaction.RollbackAsync(ct);
                TempData["NhomError"] = "Không thể tạo nhóm gia đình. Vui lòng thử lại.";
                return View(model);
            }

            TempData["NhomSuccess"] = $"Đã tạo nhóm gia đình \"{nhomMoi.TenNhom}\" thành công.";
            return RedirectToAction(nameof(Index));
        }

        // GET: /NhomGiaDinh/Edit/5
        [HttpGet]
        public async Task<IActionResult> Edit(int id, CancellationToken ct = default)
        {
            int? userId = GetCurrentUserId();
            if (userId == null)
                return RedirectToAction("Login", "Account");

            var quyen = await _accessService.KiemTraQuyenTruyCapAsync(id, userId.Value, ct);
            if (!quyen.CoQuyenSuaNhom)
            {
                TempData["NhomError"] = "Bạn không có quyền truy cập hoặc chỉnh sửa nhóm gia đình này.";
                return RedirectToAction(nameof(Index));
            }

            var nhom = await _context.NhomGiaDinh.FirstOrDefaultAsync(n => n.MaNhom == id, ct);
            if (nhom == null)
            {
                TempData["NhomError"] = "Không tìm thấy nhóm gia đình.";
                return RedirectToAction(nameof(Index));
            }

            return View(nhom);
        }

        // POST: /NhomGiaDinh/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, NhomGiaDinh model, CancellationToken ct = default)
        {
            int? userId = GetCurrentUserId();
            if (userId == null)
                return RedirectToAction("Login", "Account");

            if (id != model.MaNhom)
                return BadRequest();

            var quyen = await _accessService.KiemTraQuyenTruyCapAsync(id, userId.Value, ct);
            if (!quyen.CoQuyenSuaNhom)
            {
                TempData["NhomError"] = "Bạn không có quyền chỉnh sửa nhóm gia đình này.";
                return RedirectToAction(nameof(Index));
            }

            var nhom = await _context.NhomGiaDinh.FirstOrDefaultAsync(n => n.MaNhom == id, ct);
            if (nhom == null)
            {
                TempData["NhomError"] = "Không tìm thấy nhóm gia đình.";
                return RedirectToAction(nameof(Index));
            }

            model.TenNhom = (model.TenNhom ?? string.Empty).Trim();
            model.MoTa = string.IsNullOrWhiteSpace(model.MoTa) ? null : model.MoTa.Trim();

            ModelState.Remove(nameof(NhomGiaDinh.NguoiTaoId));
            ModelState.Remove(nameof(NhomGiaDinh.NguoiTao));
            ModelState.Remove(nameof(NhomGiaDinh.ThanhVienGiaDinhs));

            if (string.IsNullOrWhiteSpace(model.TenNhom))
            {
                ModelState.AddModelError(nameof(NhomGiaDinh.TenNhom), "Vui lòng nhập tên nhóm gia đình.");
            }
            else if (model.TenNhom.Length > 100)
            {
                ModelState.AddModelError(nameof(NhomGiaDinh.TenNhom), "Tên nhóm không được vượt quá 100 ký tự.");
            }

            if (model.MoTa != null && model.MoTa.Length > 255)
            {
                ModelState.AddModelError(nameof(NhomGiaDinh.MoTa), "Mô tả không được vượt quá 255 ký tự.");
            }

            if (!ModelState.IsValid)
                return View(model);

            nhom.TenNhom = model.TenNhom;
            nhom.MoTa = model.MoTa;

            await _context.SaveChangesAsync(ct);

            TempData["NhomSuccess"] = $"Đã cập nhật nhóm gia đình \"{nhom.TenNhom}\" thành công.";
            return RedirectToAction(nameof(Index));
        }

        // POST: /NhomGiaDinh/Delete/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(int id, CancellationToken ct = default)
        {
            int? userId = GetCurrentUserId();
            if (userId == null)
                return RedirectToAction("Login", "Account");

            var quyen = await _accessService.KiemTraQuyenTruyCapAsync(id, userId.Value, ct);
            if (!quyen.CoQuyenXoaNhom)
            {
                TempData["NhomError"] = "Chỉ người tạo nhóm mới có quyền xóa nhóm gia đình này.";
                return RedirectToAction(nameof(Index));
            }

            var nhom = await _context.NhomGiaDinh.FirstOrDefaultAsync(n => n.MaNhom == id, ct);
            if (nhom == null)
            {
                TempData["NhomError"] = "Không tìm thấy nhóm gia đình.";
                return RedirectToAction(nameof(Index));
            }

            string tenNhom = nhom.TenNhom;
            _context.NhomGiaDinh.Remove(nhom);
            await _context.SaveChangesAsync(ct);

            TempData["NhomSuccess"] = $"Đã xóa nhóm gia đình \"{tenNhom}\".";
            return RedirectToAction(nameof(Index));
        }

        // GET: /NhomGiaDinh/Details/5
        [HttpGet]
        public async Task<IActionResult> Details(int id, CancellationToken ct = default)
        {
            int? userId = GetCurrentUserId();
            if (userId == null)
                return RedirectToAction("Login", "Account");

            var quyen = await _accessService.KiemTraQuyenTruyCapAsync(id, userId.Value, ct);
            if (!quyen.CoQuyenXemNhom)
            {
                TempData["NhomError"] = "Bạn không có quyền truy cập vào nhóm gia đình này.";
                return RedirectToAction(nameof(Index));
            }

            var nhom = await _context.NhomGiaDinh
                .AsNoTracking()
                .Include(n => n.NguoiTao)
                .Include(n => n.ThanhVienGiaDinhs!)
                    .ThenInclude(tv => tv.NguoiDung)
                .FirstOrDefaultAsync(n => n.MaNhom == id, ct);

            if (nhom == null)
            {
                TempData["NhomError"] = "Không tìm thấy nhóm gia đình.";
                return RedirectToAction(nameof(Index));
            }

            var chiaSeMap = await _context.ChiaSeTaiChinh
                .AsNoTracking()
                .Where(cs => cs.MaNhom == id)
                .ToDictionaryAsync(cs => cs.ChuSoHuuId, cs => cs.CheDo, ct);

            ViewBag.CurrentUserId = userId.Value;
            ViewBag.LaTruongNhom = quyen.LaTruongNhom;
            ViewBag.QuyenTruyCap = quyen;
            ViewBag.ChiaSeMap = chiaSeMap;

            return View(nhom);
        }

        // GET: /NhomGiaDinh/KiemTraQuyen?maNhom=1
        [HttpGet]
        public async Task<IActionResult> KiemTraQuyen(int maNhom, CancellationToken ct = default)
        {
            int? userId = GetCurrentUserId();
            if (userId == null)
                return Unauthorized(new { thongBao = "Vui lòng đăng nhập để kiểm tra quyền truy cập nhóm." });

            var quyen = await _accessService.KiemTraQuyenTruyCapAsync(maNhom, userId.Value, ct);
            return Json(quyen);
        }

        // POST: /NhomGiaDinh/MoiThanhVien
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MoiThanhVien(int maNhom, string emailHoacUserName, CancellationToken ct = default)
        {
            int? userId = GetCurrentUserId();
            if (userId == null)
                return RedirectToAction("Login", "Account");

            var quyen = await _accessService.KiemTraQuyenTruyCapAsync(maNhom, userId.Value, ct);
            if (!quyen.NhomTonTai)
            {
                TempData["NhomError"] = "Không tìm thấy nhóm gia đình.";
                return RedirectToAction(nameof(Index));
            }

            if (!quyen.CoQuyenQuanLyThanhVien)
            {
                TempData["NhomError"] = "Bạn không có quyền mời thành viên vào nhóm gia đình này.";
                return RedirectToAction(quyen.CoQuyenXemNhom ? nameof(Details) : nameof(Index),
                    quyen.CoQuyenXemNhom ? new { id = maNhom } : null);
            }

            string keyword = (emailHoacUserName ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(keyword))
            {
                TempData["NhomError"] = "Vui lòng nhập Email hoặc Tên đăng nhập của người muốn mời.";
                return RedirectToAction(nameof(Details), new { id = maNhom });
            }

            var nguoiDuocMoi = await _context.NguoiDung
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Email == keyword || u.UserName == keyword, ct);

            if (nguoiDuocMoi == null)
            {
                TempData["NhomError"] = $"Không tìm thấy tài khoản nào khớp với \"{keyword}\".";
                return RedirectToAction(nameof(Details), new { id = maNhom });
            }

            if (nguoiDuocMoi.UserId == userId.Value)
            {
                TempData["NhomError"] = "Bạn đã ở trong nhóm gia đình này.";
                return RedirectToAction(nameof(Details), new { id = maNhom });
            }

            var thanhVienHienTai = await _context.ThanhVienGiaDinh
                .FirstOrDefaultAsync(tv => tv.MaNhom == maNhom && tv.UserId == nguoiDuocMoi.UserId, ct);

            if (thanhVienHienTai != null)
            {
                if (thanhVienHienTai.TrangThai == "DaThamGia")
                {
                    TempData["NhomError"] = $"{nguoiDuocMoi.HoTen} đã là thành viên của nhóm.";
                    return RedirectToAction(nameof(Details), new { id = maNhom });
                }

                if (thanhVienHienTai.TrangThai == "ChoXacNhan")
                {
                    TempData["NhomError"] = $"Đã gửi lời mời cho {nguoiDuocMoi.HoTen}, đang chờ xác nhận.";
                    return RedirectToAction(nameof(Details), new { id = maNhom });
                }

                // Nếu trước đó đã từ chối, cho phép gửi lại lời mời.
                thanhVienHienTai.TrangThai = "ChoXacNhan";
                thanhVienHienTai.VaiTro = "ThanhVien";
                thanhVienHienTai.QuyenChiaSe = "RiengTu";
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
                    QuyenChiaSe = "RiengTu",
                    NgayMoi = DateTime.Now,
                    NgayThamGia = null
                });
            }

            await _context.SaveChangesAsync(ct);

            TempData["NhomSuccess"] = $"Đã gửi lời mời tham gia nhóm tới {nguoiDuocMoi.HoTen} ({nguoiDuocMoi.Email}).";
            return RedirectToAction(nameof(Details), new { id = maNhom });
        }

        // POST: /NhomGiaDinh/ChapNhanLoiMoi
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ChapNhanLoiMoi(int maThanhVien, string? quyenChiaSe, CancellationToken ct = default)
        {
            int? userId = GetCurrentUserId();
            if (userId == null)
                return RedirectToAction("Login", "Account");

            var loiMoi = await _context.ThanhVienGiaDinh
                .Include(tv => tv.NhomGiaDinh)
                .FirstOrDefaultAsync(tv => tv.MaThanhVien == maThanhVien
                    && tv.UserId == userId.Value
                    && tv.TrangThai == "ChoXacNhan", ct);

            if (loiMoi == null)
            {
                TempData["NhomError"] = "Không tìm thấy lời mời đang chờ xác nhận.";
                return RedirectToAction(nameof(Index));
            }

            string quyenHopLe = ChiaSeTaiChinh.LaCheDoHopLe(quyenChiaSe)
                ? quyenChiaSe!
                : ChiaSeTaiChinh.RiengTu;

            DateTime now = DateTime.Now;
            loiMoi.TrangThai = "DaThamGia";
            loiMoi.QuyenChiaSe = quyenHopLe;
            loiMoi.NgayThamGia = now;

            var banGhiChiaSe = await _context.ChiaSeTaiChinh
                .FirstOrDefaultAsync(cs => cs.MaNhom == loiMoi.MaNhom && cs.ChuSoHuuId == userId.Value, ct);
            if (banGhiChiaSe == null)
            {
                _context.ChiaSeTaiChinh.Add(new ChiaSeTaiChinh
                {
                    MaNhom = loiMoi.MaNhom,
                    ChuSoHuuId = userId.Value,
                    CheDo = quyenHopLe,
                    NgayCapNhat = now
                });
            }
            else
            {
                banGhiChiaSe.CheDo = quyenHopLe;
                banGhiChiaSe.NgayCapNhat = now;
            }

            await _context.SaveChangesAsync(ct);

            TempData["NhomSuccess"] = $"Bạn đã tham gia nhóm gia đình \"{loiMoi.NhomGiaDinh?.TenNhom}\" thành công.";
            return RedirectToAction(nameof(Details), new { id = loiMoi.MaNhom });
        }

        // POST: /NhomGiaDinh/TuChoiLoiMoi
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> TuChoiLoiMoi(int maThanhVien, CancellationToken ct = default)
        {
            int? userId = GetCurrentUserId();
            if (userId == null)
                return RedirectToAction("Login", "Account");

            var loiMoi = await _context.ThanhVienGiaDinh
                .Include(tv => tv.NhomGiaDinh)
                .FirstOrDefaultAsync(tv => tv.MaThanhVien == maThanhVien
                    && tv.UserId == userId.Value
                    && tv.TrangThai == "ChoXacNhan", ct);

            if (loiMoi == null)
            {
                TempData["NhomError"] = "Không tìm thấy lời mời đang chờ xác nhận.";
                return RedirectToAction(nameof(Index));
            }

            loiMoi.TrangThai = "TuChoi";
            loiMoi.NgayThamGia = null;

            await _context.SaveChangesAsync(ct);

            TempData["NhomSuccess"] = $"Bạn đã từ chối lời mời tham gia nhóm \"{loiMoi.NhomGiaDinh?.TenNhom}\".";
            return RedirectToAction(nameof(Index));
        }

        // POST: /NhomGiaDinh/ThemThanhVien
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ThemThanhVien(int maNhom, string emailHoacUserName, string? quyenChiaSe, CancellationToken ct = default)
        {
            int? userId = GetCurrentUserId();
            if (userId == null)
                return RedirectToAction("Login", "Account");

            var quyen = await _accessService.KiemTraQuyenTruyCapAsync(maNhom, userId.Value, ct);
            if (!quyen.NhomTonTai)
            {
                TempData["NhomError"] = "Không tìm thấy nhóm gia đình.";
                return RedirectToAction(nameof(Index));
            }

            if (!quyen.CoQuyenQuanLyThanhVien)
            {
                TempData["NhomError"] = "Bạn không có quyền thêm thành viên vào nhóm gia đình này.";
                return RedirectToAction(quyen.CoQuyenXemNhom ? nameof(Details) : nameof(Index),
                    quyen.CoQuyenXemNhom ? new { id = maNhom } : null);
            }

            string keyword = (emailHoacUserName ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(keyword))
            {
                TempData["NhomError"] = "Vui lòng nhập Email hoặc Tên đăng nhập của thành viên cần thêm.";
                return RedirectToAction(nameof(Details), new { id = maNhom });
            }

            var nguoiDung = await _context.NguoiDung
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Email == keyword || u.UserName == keyword, ct);

            if (nguoiDung == null)
            {
                TempData["NhomError"] = $"Không tìm thấy tài khoản nào khớp với \"{keyword}\".";
                return RedirectToAction(nameof(Details), new { id = maNhom });
            }

            if (nguoiDung.UserId == userId.Value)
            {
                TempData["NhomError"] = "Bạn đã là thành viên của nhóm này.";
                return RedirectToAction(nameof(Details), new { id = maNhom });
            }

            // Bảo mật: trưởng nhóm KHÔNG được tự bật quyền chia sẻ dữ liệu thay thành viên khác.
            // Thành viên mới luôn mặc định RiengTu cho tới khi chính họ chủ động cấp quyền.
            const string quyenMacDinh = ChiaSeTaiChinh.RiengTu;

            DateTime now = DateTime.Now;
            var thanhVienHienTai = await _context.ThanhVienGiaDinh
                .FirstOrDefaultAsync(tv => tv.MaNhom == maNhom && tv.UserId == nguoiDung.UserId, ct);

            if (thanhVienHienTai != null)
            {
                if (thanhVienHienTai.TrangThai == "DaThamGia")
                {
                    TempData["NhomError"] = $"{nguoiDung.HoTen} đã là thành viên của nhóm.";
                    return RedirectToAction(nameof(Details), new { id = maNhom });
                }

                thanhVienHienTai.TrangThai = "DaThamGia";
                thanhVienHienTai.VaiTro = "ThanhVien";
                thanhVienHienTai.QuyenChiaSe = quyenMacDinh;
                thanhVienHienTai.NgayThamGia = now;
            }
            else
            {
                _context.ThanhVienGiaDinh.Add(new ThanhVienGiaDinh
                {
                    MaNhom = maNhom,
                    UserId = nguoiDung.UserId,
                    VaiTro = "ThanhVien",
                    TrangThai = "DaThamGia",
                    QuyenChiaSe = quyenMacDinh,
                    NgayMoi = now,
                    NgayThamGia = now
                });
            }

            var banGhiChiaSe = await _context.ChiaSeTaiChinh
                .FirstOrDefaultAsync(cs => cs.MaNhom == maNhom && cs.ChuSoHuuId == nguoiDung.UserId, ct);
            if (banGhiChiaSe == null)
            {
                _context.ChiaSeTaiChinh.Add(new ChiaSeTaiChinh
                {
                    MaNhom = maNhom,
                    ChuSoHuuId = nguoiDung.UserId,
                    CheDo = quyenMacDinh,
                    NgayCapNhat = now
                });
            }
            else
            {
                banGhiChiaSe.CheDo = quyenMacDinh;
                banGhiChiaSe.NgayCapNhat = now;
            }

            await _context.SaveChangesAsync(ct);

            TempData["NhomSuccess"] = $"Đã thêm {nguoiDung.HoTen} ({nguoiDung.Email}) vào nhóm gia đình.";
            return RedirectToAction(nameof(Details), new { id = maNhom });
        }

        // POST: /NhomGiaDinh/XoaThanhVien
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> XoaThanhVien(int maNhom, int maThanhVien, CancellationToken ct = default)
        {
            int? userId = GetCurrentUserId();
            if (userId == null)
                return RedirectToAction("Login", "Account");

            var quyen = await _accessService.KiemTraQuyenTruyCapAsync(maNhom, userId.Value, ct);
            if (!quyen.NhomTonTai)
            {
                TempData["NhomError"] = "Không tìm thấy nhóm gia đình.";
                return RedirectToAction(nameof(Index));
            }

            if (!quyen.CoQuyenQuanLyThanhVien)
            {
                TempData["NhomError"] = "Bạn không có quyền xóa thành viên khỏi nhóm gia đình này.";
                return RedirectToAction(quyen.CoQuyenXemNhom ? nameof(Details) : nameof(Index),
                    quyen.CoQuyenXemNhom ? new { id = maNhom } : null);
            }

            var nhom = await _context.NhomGiaDinh
                .AsNoTracking()
                .FirstOrDefaultAsync(n => n.MaNhom == maNhom, ct);
            if (nhom == null)
            {
                TempData["NhomError"] = "Không tìm thấy nhóm gia đình.";
                return RedirectToAction(nameof(Index));
            }

            var thanhVien = await _context.ThanhVienGiaDinh
                .Include(tv => tv.NguoiDung)
                .FirstOrDefaultAsync(tv => tv.MaThanhVien == maThanhVien && tv.MaNhom == maNhom, ct);

            if (thanhVien == null)
            {
                TempData["NhomError"] = "Không tìm thấy thành viên trong nhóm.";
                return RedirectToAction(nameof(Details), new { id = maNhom });
            }

            if (thanhVien.UserId == nhom.NguoiTaoId)
            {
                TempData["NhomError"] = "Không thể xóa người tạo nhóm khỏi nhóm gia đình.";
                return RedirectToAction(nameof(Details), new { id = maNhom });
            }

            if (thanhVien.UserId == userId.Value)
            {
                TempData["NhomError"] = "Bạn không thể tự xóa chính mình bằng chức năng này.";
                return RedirectToAction(nameof(Details), new { id = maNhom });
            }

            string tenThanhVien = thanhVien.NguoiDung?.HoTen ?? $"User #{thanhVien.UserId}";
            await _accessService.XoaQuyenChiaSeAsync(maNhom, thanhVien.UserId, ct);
            _context.ThanhVienGiaDinh.Remove(thanhVien);
            await _context.SaveChangesAsync(ct);

            TempData["NhomSuccess"] = $"Đã xóa {tenThanhVien} khỏi nhóm gia đình và thu hồi quyền chia sẻ.";
            return RedirectToAction(nameof(Details), new { id = maNhom });
        }

        // POST: /NhomGiaDinh/RoiNhom
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RoiNhom(int maNhom, CancellationToken ct = default)
        {
            int? userId = GetCurrentUserId();
            if (userId == null)
                return RedirectToAction("Login", "Account");

            var nhom = await _context.NhomGiaDinh
                .AsNoTracking()
                .FirstOrDefaultAsync(n => n.MaNhom == maNhom, ct);

            if (nhom == null)
            {
                TempData["NhomError"] = "Không tìm thấy nhóm gia đình.";
                return RedirectToAction(nameof(Index));
            }

            if (nhom.NguoiTaoId == userId.Value)
            {
                TempData["NhomError"] = "Người tạo nhóm không thể rời nhóm. Hãy xóa nhóm nếu không còn sử dụng.";
                return RedirectToAction(nameof(Details), new { id = maNhom });
            }

            var thanhVien = await _context.ThanhVienGiaDinh
                .FirstOrDefaultAsync(tv => tv.MaNhom == maNhom && tv.UserId == userId.Value && tv.TrangThai == "DaThamGia", ct);

            if (thanhVien == null)
            {
                TempData["NhomError"] = "Bạn không phải là thành viên đang tham gia nhóm này.";
                return RedirectToAction(nameof(Index));
            }

            await _accessService.XoaQuyenChiaSeAsync(maNhom, userId.Value, ct);
            _context.ThanhVienGiaDinh.Remove(thanhVien);
            await _context.SaveChangesAsync(ct);

            TempData["NhomSuccess"] = $"Bạn đã rời khỏi nhóm gia đình \"{nhom.TenNhom}\" và thu hồi toàn bộ quyền chia sẻ.";
            return RedirectToAction(nameof(Index));
        }

        // POST: /NhomGiaDinh/CapNhatVaiTro
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CapNhatVaiTro(int maNhom, int maThanhVien, string vaiTro, CancellationToken ct = default)
        {
            int? userId = GetCurrentUserId();
            if (userId == null)
                return RedirectToAction("Login", "Account");

            if (vaiTro is not ("TruongNhom" or "ThanhVien"))
            {
                TempData["NhomError"] = "Vai trò không hợp lệ. Chỉ chấp nhận Trưởng nhóm hoặc Thành viên.";
                return RedirectToAction(nameof(Details), new { id = maNhom });
            }

            var quyen = await _accessService.KiemTraQuyenTruyCapAsync(maNhom, userId.Value, ct);
            if (!quyen.NhomTonTai)
            {
                TempData["NhomError"] = "Không tìm thấy nhóm gia đình.";
                return RedirectToAction(nameof(Index));
            }

            if (!quyen.CoQuyenPhanQuyen)
            {
                TempData["NhomError"] = "Bạn không có quyền phân quyền vai trò trong nhóm gia đình này.";
                return RedirectToAction(quyen.CoQuyenXemNhom ? nameof(Details) : nameof(Index),
                    quyen.CoQuyenXemNhom ? new { id = maNhom } : null);
            }

            var nhom = await _context.NhomGiaDinh
                .AsNoTracking()
                .FirstOrDefaultAsync(n => n.MaNhom == maNhom, ct);
            if (nhom == null)
            {
                TempData["NhomError"] = "Không tìm thấy nhóm gia đình.";
                return RedirectToAction(nameof(Index));
            }

            var thanhVien = await _context.ThanhVienGiaDinh
                .Include(tv => tv.NguoiDung)
                .FirstOrDefaultAsync(tv => tv.MaThanhVien == maThanhVien && tv.MaNhom == maNhom, ct);

            if (thanhVien == null || thanhVien.TrangThai != "DaThamGia")
            {
                TempData["NhomError"] = "Chỉ có thể phân quyền cho thành viên đã tham gia nhóm.";
                return RedirectToAction(nameof(Details), new { id = maNhom });
            }

            if (thanhVien.UserId == nhom.NguoiTaoId)
            {
                TempData["NhomError"] = "Không thể thay đổi vai trò của người tạo nhóm.";
                return RedirectToAction(nameof(Details), new { id = maNhom });
            }

            if (thanhVien.UserId == userId.Value)
            {
                TempData["NhomError"] = "Bạn không thể tự thay đổi vai trò của chính mình.";
                return RedirectToAction(nameof(Details), new { id = maNhom });
            }

            thanhVien.VaiTro = vaiTro;
            await _context.SaveChangesAsync(ct);

            string tenVaiTro = vaiTro == "TruongNhom" ? "Trưởng nhóm" : "Thành viên";
            string tenThanhVien = thanhVien.NguoiDung?.HoTen ?? $"User #{thanhVien.UserId}";
            TempData["NhomSuccess"] = $"Đã cập nhật vai trò của {tenThanhVien} thành {tenVaiTro}.";
            return RedirectToAction(nameof(Details), new { id = maNhom });
        }

        // POST: /NhomGiaDinh/CapNhatQuyenChiaSe
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CapNhatQuyenChiaSe(int maNhom, string quyenChiaSe, CancellationToken ct = default)
        {
            int? userId = GetCurrentUserId();
            if (userId == null)
                return RedirectToAction("Login", "Account");

            var (thanhCong, thongBao) = await _accessService.CapNhatQuyenChiaSeAsync(
                maNhom, userId.Value, quyenChiaSe ?? string.Empty, ct);

            TempData[thanhCong ? "NhomSuccess" : "NhomError"] = thongBao;
            return RedirectToAction(nameof(Details), new { id = maNhom });
        }

        // POST: /NhomGiaDinh/ThuHoiQuyenChiaSe
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ThuHoiQuyenChiaSe(int maNhom, CancellationToken ct = default)
        {
            int? userId = GetCurrentUserId();
            if (userId == null)
                return RedirectToAction("Login", "Account");

            var (thanhCong, thongBao) = await _accessService.CapNhatQuyenChiaSeAsync(
                maNhom, userId.Value, ChiaSeTaiChinh.RiengTu, ct);

            TempData[thanhCong ? "NhomSuccess" : "NhomError"] = thongBao;
            return RedirectToAction(nameof(Details), new { id = maNhom });
        }
    }
}
