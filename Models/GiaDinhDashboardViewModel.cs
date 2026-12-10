
namespace MoneyCare.Models
{
    public class GiaDinhDashboardViewModel
    {
        public int MaNhom { get; set; }
        public string TenNhom { get; set; } = string.Empty;

        public int ThangDangXem { get; set; }
        public int NamDangXem { get; set; }

        public decimal TongThu { get; set; }
        public decimal TongChi { get; set; }
        public decimal SoDu => TongThu - TongChi;

        public decimal ThuThang { get; set; }
        public decimal ChiThang { get; set; }

        public int SoThanhVienDuocTongHop { get; set; }
        public int SoThanhVienChiTiet { get; set; }

        public List<ThongKeThangViewModel> ThongKeThang { get; set; } = new();
        public List<ThongKeDanhMucViewModel> ChiTheoDanhMuc { get; set; } = new();
        public List<GiaoDichDashboardViewModel> GiaoDichGanDay { get; set; } = new();
    }

    public class ThongKeThangViewModel
    {
        public string Thang { get; set; } = string.Empty;
        public decimal TongThu { get; set; }
        public decimal TongChi { get; set; }
    }

    public class ThongKeDanhMucViewModel
    {
        public string TenDanhMuc { get; set; } = string.Empty;
        public decimal SoTien { get; set; }
    }

    public class GiaoDichDashboardViewModel
    {
        public string TenNguoiDung { get; set; } = string.Empty;
        public string TenDanhMuc { get; set; } = string.Empty;
        public string Loai { get; set; } = string.Empty;
        public decimal SoTien { get; set; }
        public DateTime NgayGiaoDich { get; set; }
        public string? GhiChu { get; set; }
    }
}
