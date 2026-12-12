using Microsoft.EntityFrameworkCore;
using MoneyCare.Models;

namespace MoneyCare.Data
{
    public class MoneyCareContext : DbContext
    {
        public MoneyCareContext(DbContextOptions<MoneyCareContext> options)
            : base(options)
        {
        }

        public DbSet<NguoiDung> NguoiDung { get; set; }
        public DbSet<DanhMuc> DanhMuc { get; set; }
        public DbSet<GiaoDich> GiaoDich { get; set; }
        public DbSet<MucTieuTietKiem> MucTieuTietKiem { get; set; }
        public DbSet<LichSuTietKiem> LichSuTietKiem { get; set; }
        public DbSet<NganSach> NganSach { get; set; }
        public DbSet<NhomGiaDinh> NhomGiaDinh { get; set; }
        public DbSet<ThanhVienGiaDinh> ThanhVienGiaDinh { get; set; }
        public DbSet<ChiaSeTaiChinh> ChiaSeTaiChinh { get; set; }
        public DbSet<LienKetNganHang> LienKetNganHang { get; set; }
        public DbSet<TaiKhoanNganHangLienKet> TaiKhoanNganHangLienKet { get; set; }
        public DbSet<GiaoDichNganHang> GiaoDichNganHang { get; set; }
        public DbSet<LichSuDongBo> LichSuDongBo { get; set; }
        public DbSet<LichSuWebhook> LichSuWebhook { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<DanhMuc>()
                .ToTable("DanhMuc", table =>
                    table.UseSqlOutputClause(false));

            // Liên kết giao dịch với danh mục của cùng chủ tài khoản.
            modelBuilder.Entity<GiaoDich>()
                .HasOne(g => g.DanhMuc)
                .WithMany()
                .HasForeignKey(g => new { g.MaDanhMuc, g.UserId })
                .HasPrincipalKey(d => new { d.Id, d.UserId })
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<GiaoDich>()
                .HasOne(g => g.NguoiDung)
                .WithMany()
                .HasForeignKey(g => g.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<GiaoDich>()
                .HasIndex(g => new { g.UserId, g.MaThamChieuBank })
                .IsUnique()
                .HasFilter("[NguonGiaoDich] = N'BankSim' AND [MaThamChieuBank] IS NOT NULL");

            modelBuilder.Entity<NganSach>()
                .HasIndex(n => new
                {
                    n.UserId,
                    n.MaDanhMuc,
                    n.Thang,
                    n.Nam
                })
                .IsUnique();

            modelBuilder.Entity<NhomGiaDinh>()
                .HasOne(n => n.NguoiTao)
                .WithMany()
                .HasForeignKey(n => n.NguoiTaoId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<ThanhVienGiaDinh>()
                .HasIndex(t => new { t.MaNhom, t.UserId })
                .IsUnique();

            modelBuilder.Entity<ThanhVienGiaDinh>()
                .HasOne(t => t.NhomGiaDinh)
                .WithMany(n => n.ThanhVienGiaDinhs)
                .HasForeignKey(t => t.MaNhom)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<ThanhVienGiaDinh>()
                .HasOne(t => t.NguoiDung)
                .WithMany()
                .HasForeignKey(t => t.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<ChiaSeTaiChinh>()
                .HasIndex(c => new { c.MaNhom, c.ChuSoHuuId })
                .IsUnique();

            modelBuilder.Entity<ChiaSeTaiChinh>()
                .HasOne(c => c.NhomGiaDinh)
                .WithMany()
                .HasForeignKey(c => c.MaNhom)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<ChiaSeTaiChinh>()
                .HasOne(c => c.ChuSoHuu)
                .WithMany()
                .HasForeignKey(c => c.ChuSoHuuId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<LienKetNganHang>(entity =>
            {
                entity.ToTable("LienKetNganHang");
                entity.HasKey(link => link.Id);
                entity.Property(link => link.MaNganHang).HasMaxLength(30).IsRequired();
                entity.Property(link => link.TenNganHang).HasMaxLength(100).IsRequired();
                entity.HasIndex(link => link.MaNganHang).IsUnique();
            });

            modelBuilder.Entity<TaiKhoanNganHangLienKet>(entity =>
            {
                entity.ToTable("TaiKhoanNganHangLienKet");
                entity.HasKey(linkedAccount => linkedAccount.Id);
                entity.Property(linkedAccount => linkedAccount.SoTaiKhoan).HasMaxLength(50).IsRequired();
                entity.Property(linkedAccount => linkedAccount.TenChuTaiKhoan).HasMaxLength(100).IsRequired();
                entity.Property(linkedAccount => linkedAccount.TrangThai).HasMaxLength(20).IsRequired();
                entity.Property(linkedAccount => linkedAccount.NgayLienKetUtc).HasColumnType("datetime2(0)");
                entity.Property(linkedAccount => linkedAccount.TokenHetHanUtc).HasColumnType("datetime2(0)");
                entity.Property(linkedAccount => linkedAccount.SoDuKhaDung).HasColumnType("decimal(18,2)");
                entity.Property(linkedAccount => linkedAccount.CapNhatSoDuUtc).HasColumnType("datetime2(0)");
                entity.Property(linkedAccount => linkedAccount.AccessTokenBaoVe).HasMaxLength(2000).IsRequired();
                entity.Property(linkedAccount => linkedAccount.LanDongBoCuoiUtc).HasColumnType("datetime2(0)");
                entity.Property(linkedAccount => linkedAccount.MaDangKyWebhook).HasMaxLength(100);
                entity.Property(linkedAccount => linkedAccount.WebhookSecretBaoVe).HasMaxLength(2000);
                entity.HasIndex(linkedAccount => new
                {
                    linkedAccount.LienKetNganHangId,
                    linkedAccount.SoTaiKhoan
                }).IsUnique();
                entity.HasOne(linkedAccount => linkedAccount.NguoiDung)
                    .WithMany()
                    .HasForeignKey(linkedAccount => linkedAccount.UserId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(linkedAccount => linkedAccount.LienKetNganHang)
                    .WithMany()
                    .HasForeignKey(linkedAccount => linkedAccount.LienKetNganHangId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<GiaoDichNganHang>(entity =>
            {
                entity.ToTable("GiaoDichNganHang");
                entity.HasKey(transaction => transaction.Id);
                entity.Property(transaction => transaction.MaGiaoDichBank).HasMaxLength(100).IsRequired();
                entity.Property(transaction => transaction.LoaiGiaoDich).HasMaxLength(20).IsRequired();
                entity.Property(transaction => transaction.HuongGiaoDich).HasMaxLength(20).IsRequired();
                entity.Property(transaction => transaction.SoTien).HasColumnType("decimal(18,2)");
                entity.Property(transaction => transaction.DonViTien).HasMaxLength(10).IsRequired();
                entity.Property(transaction => transaction.DoiTac).HasMaxLength(150);
                entity.Property(transaction => transaction.NoiDung).HasMaxLength(500);
                entity.Property(transaction => transaction.ThoiGianGiaoDichUtc).HasColumnType("datetime2(0)");
                entity.Property(transaction => transaction.TrangThai).HasMaxLength(20).IsRequired();
                entity.Property(transaction => transaction.NgayDongBoUtc).HasColumnType("datetime2(0)");
                entity.HasIndex(transaction => new
                {
                    transaction.TaiKhoanNganHangLienKetId,
                    transaction.MaGiaoDichBank
                }).IsUnique();
                entity.HasOne(transaction => transaction.TaiKhoanNganHangLienKet)
                    .WithMany()
                    .HasForeignKey(transaction => transaction.TaiKhoanNganHangLienKetId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<LichSuDongBo>(entity =>
            {
                entity.ToTable("LichSuDongBo");
                entity.HasKey(history => history.Id);
                entity.Property(history => history.KichHoatBoi).HasMaxLength(20).IsRequired();
                entity.Property(history => history.TrangThai).HasMaxLength(20).IsRequired();
                entity.Property(history => history.BatDauUtc).HasColumnType("datetime2(0)");
                entity.Property(history => history.KetThucUtc).HasColumnType("datetime2(0)");
                entity.Property(history => history.Loi).HasMaxLength(1000);
                entity.HasOne(history => history.TaiKhoanNganHangLienKet)
                    .WithMany()
                    .HasForeignKey(history => history.TaiKhoanNganHangLienKetId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<LichSuWebhook>(entity =>
            {
                entity.ToTable("LichSuWebhook");
                entity.HasKey(history => history.Id);
                entity.Property(history => history.MaSuKien).HasMaxLength(100).IsRequired();
                entity.Property(history => history.Huong).HasMaxLength(20).IsRequired();
                entity.Property(history => history.MaGiaoDichBank).HasMaxLength(100);
                entity.Property(history => history.TrangThai).HasMaxLength(20).IsRequired();
                entity.Property(history => history.ThoiGianUtc).HasColumnType("datetime2(0)");
                entity.Property(history => history.ChiTiet).HasMaxLength(1000);
                entity.HasIndex(history => history.MaSuKien).IsUnique();
                entity.HasOne<TaiKhoanNganHangLienKet>()
                    .WithMany()
                    .HasForeignKey(history => history.TaiKhoanNganHangLienKetId)
                    .OnDelete(DeleteBehavior.Restrict);
            });
        }
    }
}
