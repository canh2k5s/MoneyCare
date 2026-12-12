namespace MoneyCare.Models
{
    public class DashboardViewModel
    {
        public bool DaDangNhap { get; set; }
        public string TenNguoiDung { get; set; } = "";
        public int Thang { get; set; }
        public int Nam { get; set; }

        // Tổng toàn bộ thời gian (dùng tính số dư khả dụng)
        public decimal TongThu { get; set; }
        public decimal TongChi { get; set; }
        public decimal TienTietKiem { get; set; }
        public decimal SoDuKhaDung => TongThu - TongChi - TienTietKiem;
        public decimal? SoDuBankSim { get; set; }
        public DateTime? CapNhatSoDuBankSimUtc { get; set; }

        // Tổng tháng hiện tại
        public decimal TongThuThang { get; set; }
        public decimal TongChiThang { get; set; }
        public decimal ConLaiThang => TongThuThang - TongChiThang;

        // Ngân sách tháng hiện tại
        public List<NganSachDashboard> NganSachThang { get; set; } = new();

        // Mục tiêu tiết kiệm
        public List<MucTieuDashboard> MucTieu { get; set; } = new();

        // Giao dịch gần đây
        public List<GiaoDichGanDay> GiaoDichGanDay { get; set; } = new();

        // Chi tiêu theo danh mục (biểu đồ tròn)
        public List<ChiTheoLoaiDashboard> ChiTheoLoai { get; set; } = new();

        // Biểu đồ cột 6 tháng gần nhất
        public List<string> BieuDoNhan { get; set; } = new();
        public List<decimal> BieuDoThu { get; set; } = new();
        public List<decimal> BieuDoChi { get; set; } = new();
    }

    public class NganSachDashboard
    {
        public string TenDanhMuc { get; set; } = "";
        public string? Icon { get; set; }
        public decimal HanMuc { get; set; }
        public decimal DaChi { get; set; }
        public decimal PhanTram => HanMuc > 0 ? Math.Round(DaChi / HanMuc * 100, 1) : 0;
        public string MucCanhBao =>
            HanMuc <= 0 ? "ok" :
            DaChi > HanMuc ? "vuot" :
            DaChi >= HanMuc * 0.8m ? "canh-bao" : "ok";
    }

    public class MucTieuDashboard
    {
        public string TenMucTieu { get; set; } = "";
        public decimal SoTienMucTieu { get; set; }
        public decimal SoTienHienTai { get; set; }
        public decimal PhanTram => SoTienMucTieu > 0
            ? Math.Min(100, Math.Round(SoTienHienTai / SoTienMucTieu * 100, 1))
            : 0;
        public string TrangThai { get; set; } = "";
    }

    public class GiaoDichGanDay
    {
        public string TenDanhMuc { get; set; } = "";
        public string? Icon { get; set; }
        public string Loai { get; set; } = "";
        public decimal SoTien { get; set; }
        public DateTime NgayGiaoDich { get; set; }
        public string? GhiChu { get; set; }
    }

    public class ChiTheoLoaiDashboard
    {
        public string TenDanhMuc { get; set; } = "";
        public decimal SoTien { get; set; }
        public string? Mau { get; set; }
    }
}
