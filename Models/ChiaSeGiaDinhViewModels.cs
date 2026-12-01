namespace MoneyCare.Models;

public sealed class GiaDinhGroupRow
{
    public int MaNhom { get; set; }
    public string TenNhom { get; set; } = "";
    public string VaiTro { get; set; } = "";
    public string TrangThai { get; set; } = "";
    public string NguoiTao { get; set; } = "";
}

public sealed class GiaDinhMemberRow
{
    public int UserId { get; set; }
    public string HoTen { get; set; } = "";
    public string UserName { get; set; } = "";
    public string VaiTro { get; set; } = "";
    public string TrangThai { get; set; } = "";
    public string CheDo { get; set; } = ChiaSeTaiChinh.RiengTu;
    public bool LaNguoiTao { get; set; }
    public DateTime? NgayCapNhat { get; set; }
}

public sealed class ChiaSeGiaDinhIndexVm
{
    public int? MaNhom { get; set; }
    public int UserId { get; set; }
    public string? TenNhom { get; set; }
    public bool LaTruongNhom { get; set; }
    public string CheDoCuaToi { get; set; } = ChiaSeTaiChinh.RiengTu;
    public DateTime? NgayCapNhatCuaToi { get; set; }
    public List<GiaDinhGroupRow> DanhSachNhom { get; set; } = new();
    public List<GiaDinhGroupRow> LoiMoi { get; set; } = new();
    public List<GiaDinhMemberRow> ThanhVien { get; set; } = new();
}

public sealed class ChiaSeThongKeThang
{
    public string Thang { get; set; } = "";
    public decimal TongThu { get; set; }
    public decimal TongChi { get; set; }
}

public sealed class ChiaSeGiaoDich
{
    public DateTime NgayGiaoDich { get; set; }
    public string DanhMuc { get; set; } = "";
    public string Loai { get; set; } = "";
    public decimal SoTien { get; set; }
    public string? GhiChu { get; set; }
}

public sealed class XemChiaSeVm
{
    public int MaNhom { get; set; }
    public string TenNhom { get; set; } = "";
    public int ChuSoHuuId { get; set; }
    public string ChuSoHuu { get; set; } = "";
    public bool LaDuLieuCuaToi { get; set; }
    public string CheDo { get; set; } = ChiaSeTaiChinh.RiengTu;
    public decimal TongThu { get; set; }
    public decimal TongChi { get; set; }
    public List<ChiaSeThongKeThang> TheoThang { get; set; } = new();
    public List<ChiaSeGiaoDich> GiaoDich { get; set; } = new();
}
