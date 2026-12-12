using System.ComponentModel.DataAnnotations;

namespace MoneyCare.Models;

public class LienKetNganHang
{
    public int Id { get; set; }

    [Required, StringLength(30)]
    public string MaNganHang { get; set; } = string.Empty;

    [Required, StringLength(100)]
    public string TenNganHang { get; set; } = string.Empty;

    public bool DangHoatDong { get; set; } = true;
}
