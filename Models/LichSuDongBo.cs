using System.ComponentModel.DataAnnotations;

namespace MoneyCare.Models;

public class LichSuDongBo
{
    public int Id { get; set; }
    public int TaiKhoanNganHangLienKetId { get; set; }

    [Required, StringLength(20)]
    public string KichHoatBoi { get; set; } = string.Empty;

    [Required, StringLength(20)]
    public string TrangThai { get; set; } = "Processing";

    public DateTime BatDauUtc { get; set; }
    public DateTime? KetThucUtc { get; set; }
    public int SoGiaoDichKiemTra { get; set; }
    public int SoGiaoDichMoi { get; set; }
    public int SoGiaoDichTrung { get; set; }
    public int SoGiaoDichBoQua { get; set; }

    [StringLength(1000)]
    public string? Loi { get; set; }

    public TaiKhoanNganHangLienKet? TaiKhoanNganHangLienKet { get; set; }
}
