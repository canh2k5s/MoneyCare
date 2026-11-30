using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MoneyCare.Models
{
    [Table("ThanhVienGiaDinh", Schema = "dbo")]
    public class ThanhVienGiaDinh
    {
        [Key]
        public int MaThanhVien { get; set; }

        [Required(ErrorMessage = "Vui lòng chọn nhóm gia đình.")]
        public int MaNhom { get; set; }

        [Required(ErrorMessage = "Vui lòng chọn người dùng.")]
        public int UserId { get; set; }

        [Required(ErrorMessage = "Vui lòng chọn vai trò thành viên.")]
        [StringLength(20, ErrorMessage = "Vai trò không được vượt quá 20 ký tự.")]
        [RegularExpression("^(TruongNhom|ThanhVien)$", ErrorMessage = "Vai trò chỉ chấp nhận TruongNhom hoặc ThanhVien.")]
        public string VaiTro { get; set; } = "ThanhVien";

        [Required(ErrorMessage = "Vui lòng chọn trạng thái thành viên.")]
        [StringLength(20, ErrorMessage = "Trạng thái không được vượt quá 20 ký tự.")]
        [RegularExpression("^(ChoXacNhan|DaThamGia|TuChoi)$", ErrorMessage = "Trạng thái chỉ chấp nhận ChoXacNhan, DaThamGia hoặc TuChoi.")]
        public string TrangThai { get; set; } = "ChoXacNhan";

        [Required(ErrorMessage = "Vui lòng chọn quyền chia sẻ.")]
        [StringLength(20, ErrorMessage = "Quyền chia sẻ không được vượt quá 20 ký tự.")]
        [RegularExpression("^(RiengTu|TongHop|ChiTiet)$", ErrorMessage = "Quyền chia sẻ chỉ chấp nhận RiengTu, TongHop hoặc ChiTiet.")]
        public string QuyenChiaSe { get; set; } = "RiengTu";

        [Column(TypeName = "datetime")]
        public DateTime NgayMoi { get; set; } = DateTime.Now;

        [Column(TypeName = "datetime")]
        public DateTime? NgayThamGia { get; set; }

        // Navigation properties
        [ForeignKey("MaNhom")]
        public virtual NhomGiaDinh? NhomGiaDinh { get; set; }

        [ForeignKey("UserId")]
        public virtual NguoiDung? NguoiDung { get; set; }
    }
}
