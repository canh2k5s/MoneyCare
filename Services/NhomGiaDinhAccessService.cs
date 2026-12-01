using Microsoft.EntityFrameworkCore;
using MoneyCare.Data;
using MoneyCare.Models;

namespace MoneyCare.Services
{
    public sealed class QuyenTruyCapNhomResult
    {
        public bool NhomTonTai { get; init; }
        public int MaNhom { get; init; }
        public int UserId { get; init; }
        public bool LaNguoiTao { get; init; }
        public bool LaThanhVienHopLe { get; init; }
        public bool LaTruongNhom { get; init; }
        public string? VaiTro { get; init; }
        public string? TrangThaiThanhVien { get; init; }
        public string QuyenChiaSe { get; init; } = ChiaSeTaiChinh.RiengTu;

        public bool CoQuyenXemNhom => NhomTonTai && LaThanhVienHopLe;
        public bool CoQuyenSuaNhom => NhomTonTai && LaTruongNhom;
        public bool CoQuyenXoaNhom => NhomTonTai && LaNguoiTao;
        public bool CoQuyenQuanLyThanhVien => NhomTonTai && LaTruongNhom;
        public bool CoQuyenPhanQuyen => NhomTonTai && LaTruongNhom;
    }

    public enum MucQuyenXemTaiChinh
    {
        KhongDuocPhep = 0,
        TongHop = 1,
        ChiTiet = 2
    }

    public sealed class NhomGiaDinhAccessService
    {
        private readonly MoneyCareContext _context;

        public NhomGiaDinhAccessService(MoneyCareContext context)
        {
            _context = context;
        }

        /// <summary>
        /// Kiểm tra toàn bộ quyền truy cập của một tài khoản đối với một nhóm gia đình cụ thể.
        /// </summary>
        public async Task<QuyenTruyCapNhomResult> KiemTraQuyenTruyCapAsync(
            int maNhom,
            int userId,
            CancellationToken ct = default)
        {
            var nhomInfo = await _context.NhomGiaDinh
                .AsNoTracking()
                .Where(n => n.MaNhom == maNhom)
                .Select(n => new { n.MaNhom, n.NguoiTaoId })
                .FirstOrDefaultAsync(ct);

            if (nhomInfo == null)
            {
                return new QuyenTruyCapNhomResult
                {
                    NhomTonTai = false,
                    MaNhom = maNhom,
                    UserId = userId
                };
            }

            var thanhVien = await _context.ThanhVienGiaDinh
                .AsNoTracking()
                .Where(tv => tv.MaNhom == maNhom && tv.UserId == userId)
                .Select(tv => new { tv.VaiTro, tv.TrangThai, tv.QuyenChiaSe })
                .FirstOrDefaultAsync(ct);

            bool laNguoiTao = nhomInfo.NguoiTaoId == userId;
            bool daThamGia = thanhVien != null && thanhVien.TrangThai == "DaThamGia";
            bool laThanhVienHopLe = laNguoiTao || daThamGia;
            bool laTruongNhom = laNguoiTao || (daThamGia && thanhVien!.VaiTro == "TruongNhom");

            string cheDoChiaSe = ChiaSeTaiChinh.RiengTu;
            if (laThanhVienHopLe)
            {
                var chiaSe = await _context.ChiaSeTaiChinh
                    .AsNoTracking()
                    .Where(cs => cs.MaNhom == maNhom && cs.ChuSoHuuId == userId)
                    .Select(cs => cs.CheDo)
                    .FirstOrDefaultAsync(ct);

                if (ChiaSeTaiChinh.LaCheDoHopLe(chiaSe))
                {
                    cheDoChiaSe = chiaSe!;
                }
            }

            return new QuyenTruyCapNhomResult
            {
                NhomTonTai = true,
                MaNhom = maNhom,
                UserId = userId,
                LaNguoiTao = laNguoiTao,
                LaThanhVienHopLe = laThanhVienHopLe,
                LaTruongNhom = laTruongNhom,
                VaiTro = laTruongNhom ? "TruongNhom" : thanhVien?.VaiTro,
                TrangThaiThanhVien = thanhVien?.TrangThai ?? (laNguoiTao ? "DaThamGia" : null),
                QuyenChiaSe = cheDoChiaSe
            };
        }

        /// <summary>
        /// Kiểm tra mức quyền xem dữ liệu tài chính của một thành viên khác trong cùng nhóm gia đình.
        /// Nguyên tắc từ chối mặc định: chỉ cho phép khi cả hai là thành viên hợp lệ cùng nhóm
        /// và chủ sở hữu đã chủ động bật TongHop hoặc ChiTiet trong bảng ChiaSeTaiChinh.
        /// </summary>
        public async Task<MucQuyenXemTaiChinh> KiemTraQuyenXemTaiChinhAsync(
            int maNhom,
            int viewerUserId,
            int targetUserId,
            CancellationToken ct = default)
        {
            var quyenNguoiXem = await KiemTraQuyenTruyCapAsync(maNhom, viewerUserId, ct);
            if (!quyenNguoiXem.CoQuyenXemNhom)
                return MucQuyenXemTaiChinh.KhongDuocPhep;

            if (viewerUserId == targetUserId)
                return MucQuyenXemTaiChinh.ChiTiet;

            var quyenChuSoHuu = await KiemTraQuyenTruyCapAsync(maNhom, targetUserId, ct);
            if (!quyenChuSoHuu.CoQuyenXemNhom)
                return MucQuyenXemTaiChinh.KhongDuocPhep;

            var cheDo = await _context.ChiaSeTaiChinh
                .AsNoTracking()
                .Where(cs => cs.MaNhom == maNhom && cs.ChuSoHuuId == targetUserId)
                .Select(cs => cs.CheDo)
                .FirstOrDefaultAsync(ct);

            return cheDo switch
            {
                ChiaSeTaiChinh.ChiTiet => MucQuyenXemTaiChinh.ChiTiet,
                ChiaSeTaiChinh.TongHop => MucQuyenXemTaiChinh.TongHop,
                _ => MucQuyenXemTaiChinh.KhongDuocPhep
            };
        }

        /// <summary>
        /// Thiết lập, thay đổi hoặc thu hồi (RiengTu) quyền chia sẻ tài chính của chính chủ sở hữu.
        /// Đồng bộ cả bảng ChiaSeTaiChinh và cột ThanhVienGiaDinh.QuyenChiaSe.
        /// </summary>
        public async Task<(bool ThanhCong, string ThongBao)> CapNhatQuyenChiaSeAsync(
            int maNhom,
            int chuSoHuuId,
            string cheDo,
            CancellationToken ct = default)
        {
            if (!ChiaSeTaiChinh.LaCheDoHopLe(cheDo))
                return (false, "Chế độ chia sẻ không hợp lệ. Chỉ chấp nhận Riêng tư, Tổng hợp hoặc Chi tiết.");

            var thanhVien = await _context.ThanhVienGiaDinh
                .FirstOrDefaultAsync(tv => tv.MaNhom == maNhom
                    && tv.UserId == chuSoHuuId
                    && tv.TrangThai == "DaThamGia", ct);

            if (thanhVien == null)
                return (false, "Bạn không phải là thành viên đang tham gia nhóm này.");

            var now = DateTime.Now;
            var banGhi = await _context.ChiaSeTaiChinh
                .FirstOrDefaultAsync(cs => cs.MaNhom == maNhom && cs.ChuSoHuuId == chuSoHuuId, ct);

            if (banGhi == null)
            {
                _context.ChiaSeTaiChinh.Add(new ChiaSeTaiChinh
                {
                    MaNhom = maNhom,
                    ChuSoHuuId = chuSoHuuId,
                    CheDo = cheDo,
                    NgayCapNhat = now
                });
            }
            else
            {
                banGhi.CheDo = cheDo;
                banGhi.NgayCapNhat = now;
            }

            thanhVien.QuyenChiaSe = cheDo;
            await _context.SaveChangesAsync(ct);

            string thongBao = cheDo switch
            {
                ChiaSeTaiChinh.RiengTu => "Đã thu hồi quyền chia sẻ. Dữ liệu của bạn hiện ở chế độ Riêng tư.",
                ChiaSeTaiChinh.TongHop => "Đã cập nhật quyền chia sẻ sang chế độ Tổng hợp thu chi.",
                ChiaSeTaiChinh.ChiTiet => "Đã cập nhật quyền chia sẻ sang chế độ Chi tiết giao dịch.",
                _ => "Đã cập nhật quyền chia sẻ tài chính."
            };

            return (true, thongBao);
        }

        /// <summary>
        /// Xóa thiết lập chia sẻ khi thành viên rời nhóm hoặc bị xóa khỏi nhóm.
        /// </summary>
        public async Task XoaQuyenChiaSeAsync(int maNhom, int chuSoHuuId, CancellationToken ct = default)
        {
            var banGhi = await _context.ChiaSeTaiChinh
                .FirstOrDefaultAsync(cs => cs.MaNhom == maNhom && cs.ChuSoHuuId == chuSoHuuId, ct);

            if (banGhi != null)
            {
                _context.ChiaSeTaiChinh.Remove(banGhi);
            }
        }
    }
}
