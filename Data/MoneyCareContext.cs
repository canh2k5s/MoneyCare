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
        }
    }
}
