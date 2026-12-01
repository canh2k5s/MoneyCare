using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MoneyCare.Models;

// Issue #25: mức chủ tài khoản đồng ý chia sẻ cho một nhóm gia đình cụ thể.
// Không có bản ghi hoặc CheDo=RiengTu nghĩa là KHÔNG có quyền xem.
[Table("ChiaSeTaiChinh")]
public sealed class ChiaSeTaiChinh
{
    [Key] public int MaChiaSe { get; set; }
    public int MaNhom { get; set; }
    public int ChuSoHuuId { get; set; }
    [Required, StringLength(10)] public string CheDo { get; set; } = "RiengTu";
    public DateTime NgayCapNhat { get; set; } = DateTime.Now;
}
