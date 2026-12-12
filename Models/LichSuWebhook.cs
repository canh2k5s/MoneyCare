using System.ComponentModel.DataAnnotations;

namespace MoneyCare.Models;

public class LichSuWebhook
{
    public int Id { get; set; }
    public int? TaiKhoanNganHangLienKetId { get; set; }

    [Required, StringLength(100)]
    public string MaSuKien { get; set; } = string.Empty;

    [Required, StringLength(20)]
    public string Huong { get; set; } = "Received";

    [StringLength(100)]
    public string? MaGiaoDichBank { get; set; }

    [Required, StringLength(20)]
    public string TrangThai { get; set; } = "Received";

    public DateTime ThoiGianUtc { get; set; }

    [StringLength(1000)]
    public string? ChiTiet { get; set; }
}
