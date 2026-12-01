using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MoneyCare.Models
{
    /// <summary>
    /// Lưu thiết lập quyền chia sẻ dữ liệu tài chính của chủ tài khoản trong một nhóm gia đình.
    /// Nguyên tắc từ chối mặc định: không có bản ghi hoặc CheDo = "RiengTu" => không ai khác được phép xem.
    /// </summary>
    [Table("ChiaSeTaiChinh", Schema = "dbo")]
    public class ChiaSeTaiChinh
    {
        public const string RiengTu = "RiengTu";
        public const string TongHop = "TongHop";
        public const string ChiTiet = "ChiTiet";

        public static bool LaCheDoHopLe(string? cheDo) =>
            cheDo is RiengTu or TongHop or ChiTiet;

        [Key]
        public int MaChiaSe { get; set; }

        [Required(ErrorMessage = "Vui lòng chọn nhóm gia đình.")]
        public int MaNhom { get; set; }

        [Required(ErrorMessage = "Vui lòng xác định chủ sở hữu dữ liệu.")]
        public int ChuSoHuuId { get; set; }

        [Required(ErrorMessage = "Vui lòng chọn chế độ chia sẻ.")]
        [StringLength(20, ErrorMessage = "Chế độ chia sẻ không được vượt quá 20 ký tự.")]
        [RegularExpression("^(RiengTu|TongHop|ChiTiet)$",
            ErrorMessage = "Chế độ chia sẻ chỉ chấp nhận RiengTu, TongHop hoặc ChiTiet.")]
        public string CheDo { get; set; } = RiengTu;

        [Column(TypeName = "datetime2(0)")]
        public DateTime NgayCapNhat { get; set; } = DateTime.Now;

        // Navigation properties
        [ForeignKey(nameof(MaNhom))]
        public virtual NhomGiaDinh? NhomGiaDinh { get; set; }

        [ForeignKey(nameof(ChuSoHuuId))]
        public virtual NguoiDung? ChuSoHuu { get; set; }
    }
}
