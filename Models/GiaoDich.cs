using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MoneyCare.Models
{
    // Sổ Thu/Chi dùng chung cho giao dịch, ngân sách và tiết kiệm.
    [Table("GiaoDich", Schema = "dbo")]
    public class GiaoDich
    {
        [Key]
        public int MaGiaoDich { get; set; }

        public int UserId { get; set; }

        public int MaDanhMuc { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal SoTien { get; set; }

        [Column(TypeName = "datetime2(0)")]
        public DateTime NgayGiaoDich { get; set; }

        [StringLength(500)]
        public string? GhiChu { get; set; }

        [StringLength(20)]
        public string NguonGiaoDich { get; set; } = "ThuCong";

        [StringLength(100)]
        public string? MaThamChieuBank { get; set; }

        // Loại Thu/Chi được lấy từ danh mục, không lưu trùng trong giao dịch.
        public NguoiDung? NguoiDung { get; set; }
        public DanhMuc? DanhMuc { get; set; }
    }
}
