using Microsoft.EntityFrameworkCore;
using MoneyCare.Data;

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
        public string? QuyenChiaSe { get; init; }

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
                QuyenChiaSe = thanhVien?.QuyenChiaSe
            };
        }

        /// <summary>
        /// Kiểm tra mức quyền xem dữ liệu tài chính của một thành viên khác trong cùng nhóm gia đình.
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

            var targetMember = await _context.ThanhVienGiaDinh
                .AsNoTracking()
                .Where(tv => tv.MaNhom == maNhom && tv.UserId == targetUserId && tv.TrangThai == "DaThamGia")
                .Select(tv => tv.QuyenChiaSe)
                .FirstOrDefaultAsync(ct);

            return targetMember switch
            {
                "ChiTiet" => MucQuyenXemTaiChinh.ChiTiet,
                "TongHop" => MucQuyenXemTaiChinh.TongHop,
                _ => MucQuyenXemTaiChinh.KhongDuocPhep
            };
        }
    }
}
