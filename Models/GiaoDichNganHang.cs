using System.ComponentModel.DataAnnotations;

namespace MoneyCare.Models;

public class GiaoDichNganHang
{
    public int Id { get; set; }
    public int TaiKhoanNganHangLienKetId { get; set; }

    [Required, StringLength(100)]
    public string MaGiaoDichBank { get; set; } = string.Empty;

    [Required, StringLength(20)]
    public string LoaiGiaoDich { get; set; } = string.Empty;

    [Required, StringLength(20)]
    public string HuongGiaoDich { get; set; } = string.Empty;

    public decimal SoTien { get; set; }

    [Required, StringLength(10)]
    public string DonViTien { get; set; } = "VND";

    [StringLength(150)]
    public string DoiTac { get; set; } = string.Empty;

    [StringLength(500)]
    public string NoiDung { get; set; } = string.Empty;

    public DateTime ThoiGianGiaoDichUtc { get; set; }

    [Required, StringLength(20)]
    public string TrangThai { get; set; } = string.Empty;

    public bool DaDongBo { get; set; }
    public DateTime? NgayDongBoUtc { get; set; }
    public int? MaGiaoDichMoneyCare { get; set; }

    public TaiKhoanNganHangLienKet? TaiKhoanNganHangLienKet { get; set; }
}
