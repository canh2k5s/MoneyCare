using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MoneyCare.Models
{
    [Table("NhomGiaDinh", Schema = "dbo")]
    public class NhomGiaDinh
    {
        [Key]
        public int MaNhom { get; set; }

        [Required(ErrorMessage = "Vui lòng nhập tên nhóm gia đình.")]
        [StringLength(100, ErrorMessage = "Tên nhóm không được vượt quá 100 ký tự.")]
        public string TenNhom { get; set; } = string.Empty;

        [StringLength(300, ErrorMessage = "Mô tả không được vượt quá 300 ký tự.")]
        public string? MoTa { get; set; }

        [Required(ErrorMessage = "Mã mời không được để trống.")]
        [StringLength(20, ErrorMessage = "Mã mời không được vượt quá 20 ký tự.")]
        public string MaMoi { get; set; } = string.Empty;

        [Required]
        public int NguoiTaoId { get; set; }

        [Column(TypeName = "datetime2(0)")]
        public DateTime NgayTao { get; set; } = DateTime.Now;

        [Required]
        [StringLength(20)]
        public string TrangThai { get; set; } = "DangHoatDong"; // DangHoatDong, TamNgung, DaDong

        // Navigation property
        [ForeignKey("NguoiTaoId")]
        public virtual NguoiDung? NguoiTao { get; set; }
    }
}
