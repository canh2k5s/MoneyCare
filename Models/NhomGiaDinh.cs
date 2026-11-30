using System;
using System.Collections.Generic;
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

        [StringLength(255, ErrorMessage = "Mô tả không được vượt quá 255 ký tự.")]
        public string? MoTa { get; set; }

        [Required(ErrorMessage = "Vui lòng xác định người tạo nhóm.")]
        public int NguoiTaoId { get; set; }

        [Column(TypeName = "datetime")]
        public DateTime NgayTao { get; set; } = DateTime.Now;

        // Navigation properties
        [ForeignKey("NguoiTaoId")]
        public virtual NguoiDung? NguoiTao { get; set; }

        public virtual ICollection<ThanhVienGiaDinh>? ThanhVienGiaDinhs { get; set; }
    }
}
