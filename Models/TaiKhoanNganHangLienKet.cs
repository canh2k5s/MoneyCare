using System.ComponentModel.DataAnnotations;

namespace MoneyCare.Models;

public class TaiKhoanNganHangLienKet
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public int LienKetNganHangId { get; set; }

    [Required, StringLength(50)]
    public string SoTaiKhoan { get; set; } = string.Empty;

    [Required, StringLength(100)]
    public string TenChuTaiKhoan { get; set; } = string.Empty;

    [StringLength(20)]
    public string TrangThai { get; set; } = "Connected";

    public DateTime NgayLienKetUtc { get; set; }
    public DateTime? TokenHetHanUtc { get; set; }
    public decimal SoDuKhaDung { get; set; }
    public DateTime? CapNhatSoDuUtc { get; set; }
    public DateTime? LanDongBoCuoiUtc { get; set; }
    public string? MaDangKyWebhook { get; set; }
    public string? WebhookSecretBaoVe { get; set; }

    [Required]
    public string AccessTokenBaoVe { get; set; } = string.Empty;

    public NguoiDung? NguoiDung { get; set; }
    public LienKetNganHang? LienKetNganHang { get; set; }
}
