using Microsoft.EntityFrameworkCore;
using MoneyCare.Data;
using MoneyCare.Services;
using Microsoft.AspNetCore.DataProtection;

var builder = WebApplication.CreateBuilder(args);

// Đăng ký MVC
builder.Services.AddControllersWithViews();
builder.Services.AddDataProtection();
builder.Services.AddHttpClient(nameof(BankSimApiClient), client =>
{
    client.Timeout = TimeSpan.FromSeconds(15);
});
builder.Services.AddScoped<BankSimApiClient>();
builder.Services.AddScoped<BankSimSyncService>();
builder.Services.AddHostedService<BankSimSyncBackgroundService>();

// Kết nối SQL Server
builder.Services.AddDbContext<MoneyCareContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

// Đăng ký dịch vụ kiểm tra quyền truy cập nhóm gia đình
builder.Services.AddScoped<NhomGiaDinhAccessService>();

// Đăng ký Session
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession();

var app = builder.Build();

// Đảm bảo bảng ChiaSeTaiChinh tồn tại và đồng bộ dữ liệu chia sẻ từ ThanhVienGiaDinh khi khởi động
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<MoneyCareContext>();
    db.Database.ExecuteSqlRaw(@"
IF OBJECT_ID(N'[dbo].[ChiaSeTaiChinh]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[ChiaSeTaiChinh](
        [MaChiaSe] [int] IDENTITY(1,1) NOT NULL,
        [MaNhom] [int] NOT NULL,
        [ChuSoHuuId] [int] NOT NULL,
        [CheDo] [nvarchar](20) NOT NULL CONSTRAINT [DF_ChiaSeTaiChinh_CheDo] DEFAULT (N'RiengTu'),
        [NgayCapNhat] [datetime2](0) NOT NULL CONSTRAINT [DF_ChiaSeTaiChinh_NgayCapNhat] DEFAULT (SYSDATETIME()),
        CONSTRAINT [PK_ChiaSeTaiChinh] PRIMARY KEY CLUSTERED ([MaChiaSe] ASC),
        CONSTRAINT [UQ_ChiaSeTaiChinh_Nhom_ChuSoHuu] UNIQUE NONCLUSTERED ([MaNhom] ASC, [ChuSoHuuId] ASC),
        CONSTRAINT [FK_ChiaSeTaiChinh_NhomGiaDinh] FOREIGN KEY ([MaNhom])
            REFERENCES [dbo].[NhomGiaDinh] ([MaNhom]) ON DELETE CASCADE,
        CONSTRAINT [FK_ChiaSeTaiChinh_NguoiDung] FOREIGN KEY ([ChuSoHuuId])
            REFERENCES [dbo].[NguoiDung] ([UserId]),
        CONSTRAINT [CK_ChiaSeTaiChinh_CheDo] CHECK ([CheDo] IN (N'RiengTu', N'TongHop', N'ChiTiet'))
    );

    INSERT INTO [dbo].[ChiaSeTaiChinh] ([MaNhom], [ChuSoHuuId], [CheDo], [NgayCapNhat])
    SELECT tv.[MaNhom], tv.[UserId], tv.[QuyenChiaSe], SYSDATETIME()
    FROM [dbo].[ThanhVienGiaDinh] tv
    WHERE tv.[TrangThai] = N'DaThamGia';
END");

    db.Database.ExecuteSqlRaw("""
        IF OBJECT_ID(N'dbo.LienKetNganHang', N'U') IS NULL
        BEGIN
            CREATE TABLE dbo.LienKetNganHang
            (
                Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_LienKetNganHang PRIMARY KEY,
                MaNganHang nvarchar(30) NOT NULL,
                TenNganHang nvarchar(100) NOT NULL,
                DangHoatDong bit NOT NULL CONSTRAINT DF_LienKetNganHang_DangHoatDong DEFAULT (1),
                CONSTRAINT UQ_LienKetNganHang_MaNganHang UNIQUE (MaNganHang)
            );
        END;

        IF NOT EXISTS
        (
            SELECT 1 FROM sys.indexes
            WHERE object_id = OBJECT_ID(N'dbo.LienKetNganHang')
              AND name IN (N'IX_LienKetNganHang_MaNganHang', N'UQ_LienKetNganHang_MaNganHang')
        )
            CREATE UNIQUE INDEX IX_LienKetNganHang_MaNganHang
                ON dbo.LienKetNganHang(MaNganHang);

        IF NOT EXISTS (SELECT 1 FROM dbo.LienKetNganHang WHERE MaNganHang = N'NOVABANK')
            INSERT INTO dbo.LienKetNganHang(MaNganHang, TenNganHang, DangHoatDong)
            VALUES (N'NOVABANK', N'NovaBank / BankSim', 1);

        IF OBJECT_ID(N'dbo.TaiKhoanNganHangLienKet', N'U') IS NULL
        BEGIN
            CREATE TABLE dbo.TaiKhoanNganHangLienKet
            (
                Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_TaiKhoanNganHangLienKet PRIMARY KEY,
                UserId int NOT NULL,
                LienKetNganHangId int NOT NULL,
                SoTaiKhoan nvarchar(50) NOT NULL,
                TenChuTaiKhoan nvarchar(100) NOT NULL,
                TrangThai nvarchar(20) NOT NULL CONSTRAINT DF_TKNHL_TrangThai DEFAULT (N'Connected'),
                NgayLienKetUtc datetime2(0) NOT NULL CONSTRAINT DF_TKNHL_NgayLienKet DEFAULT (SYSUTCDATETIME()),
                TokenHetHanUtc datetime2(0) NULL,
                SoDuKhaDung decimal(18,2) NOT NULL CONSTRAINT DF_TKNHL_SoDu DEFAULT (0),
                CapNhatSoDuUtc datetime2(0) NULL,
                AccessTokenBaoVe nvarchar(2000) NOT NULL,
                LanDongBoCuoiUtc datetime2(0) NULL,
                MaDangKyWebhook nvarchar(100) NULL,
                WebhookSecretBaoVe nvarchar(2000) NULL,
                CONSTRAINT FK_TKNHL_NguoiDung FOREIGN KEY (UserId)
                    REFERENCES dbo.NguoiDung(UserId),
                CONSTRAINT FK_TKNHL_LienKetNganHang FOREIGN KEY (LienKetNganHangId)
                    REFERENCES dbo.LienKetNganHang(Id),
                CONSTRAINT CK_TKNHL_TrangThai CHECK (TrangThai IN (N'Connected', N'Revoked'))
            );
        END;

        IF COL_LENGTH(N'dbo.TaiKhoanNganHangLienKet', N'LanDongBoCuoiUtc') IS NULL
            ALTER TABLE dbo.TaiKhoanNganHangLienKet ADD LanDongBoCuoiUtc datetime2(0) NULL;
        IF COL_LENGTH(N'dbo.TaiKhoanNganHangLienKet', N'MaDangKyWebhook') IS NULL
            ALTER TABLE dbo.TaiKhoanNganHangLienKet ADD MaDangKyWebhook nvarchar(100) NULL;
        IF COL_LENGTH(N'dbo.TaiKhoanNganHangLienKet', N'WebhookSecretBaoVe') IS NULL
            ALTER TABLE dbo.TaiKhoanNganHangLienKet ADD WebhookSecretBaoVe nvarchar(2000) NULL;

        IF NOT EXISTS
        (
            SELECT 1 FROM sys.indexes
            WHERE object_id = OBJECT_ID(N'dbo.TaiKhoanNganHangLienKet')
              AND name IN (N'IX_TKNHL_NganHang_SoTaiKhoan', N'UX_TKNHL_NganHang_SoTaiKhoan')
        )
            CREATE UNIQUE INDEX UX_TKNHL_NganHang_SoTaiKhoan
                ON dbo.TaiKhoanNganHangLienKet(LienKetNganHangId, SoTaiKhoan);

        IF NOT EXISTS
        (
            SELECT 1 FROM sys.indexes
            WHERE object_id = OBJECT_ID(N'dbo.TaiKhoanNganHangLienKet')
              AND name = N'IX_TKNHL_UserId_TrangThai'
        )
            CREATE INDEX IX_TKNHL_UserId_TrangThai
                ON dbo.TaiKhoanNganHangLienKet(UserId, TrangThai);

        IF COL_LENGTH(N'dbo.GiaoDich', N'NguonGiaoDich') IS NULL
            ALTER TABLE dbo.GiaoDich
                ADD NguonGiaoDich nvarchar(20) NOT NULL
                    CONSTRAINT DF_GiaoDich_NguonGiaoDich DEFAULT (N'ThuCong');
        IF COL_LENGTH(N'dbo.GiaoDich', N'MaThamChieuBank') IS NULL
            ALTER TABLE dbo.GiaoDich ADD MaThamChieuBank nvarchar(100) NULL;

        IF NOT EXISTS
        (
            SELECT 1 FROM sys.indexes
            WHERE object_id = OBJECT_ID(N'dbo.GiaoDich')
              AND name = N'UX_GiaoDich_User_BankReference'
        )
            CREATE UNIQUE INDEX UX_GiaoDich_User_BankReference
                ON dbo.GiaoDich(UserId, MaThamChieuBank)
                WHERE NguonGiaoDich = N'BankSim' AND MaThamChieuBank IS NOT NULL;

        IF OBJECT_ID(N'dbo.GiaoDichNganHang', N'U') IS NULL
        BEGIN
            CREATE TABLE dbo.GiaoDichNganHang
            (
                Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_GiaoDichNganHang PRIMARY KEY,
                TaiKhoanNganHangLienKetId int NOT NULL,
                MaGiaoDichBank nvarchar(100) NOT NULL,
                LoaiGiaoDich nvarchar(20) NOT NULL,
                HuongGiaoDich nvarchar(20) NOT NULL,
                SoTien decimal(18,2) NOT NULL,
                DonViTien nvarchar(10) NOT NULL CONSTRAINT DF_GDNH_DonVi DEFAULT (N'VND'),
                DoiTac nvarchar(150) NOT NULL CONSTRAINT DF_GDNH_DoiTac DEFAULT (N''),
                NoiDung nvarchar(500) NOT NULL CONSTRAINT DF_GDNH_NoiDung DEFAULT (N''),
                ThoiGianGiaoDichUtc datetime2(0) NOT NULL,
                TrangThai nvarchar(20) NOT NULL,
                DaDongBo bit NOT NULL CONSTRAINT DF_GDNH_DaDongBo DEFAULT (0),
                NgayDongBoUtc datetime2(0) NULL,
                MaGiaoDichMoneyCare int NULL,
                CONSTRAINT FK_GDNH_TaiKhoanLienKet FOREIGN KEY (TaiKhoanNganHangLienKetId)
                    REFERENCES dbo.TaiKhoanNganHangLienKet(Id),
                CONSTRAINT CK_GDNH_SoTien CHECK (SoTien >= 0)
            );
        END;

        IF NOT EXISTS
        (
            SELECT 1 FROM sys.indexes
            WHERE object_id = OBJECT_ID(N'dbo.GiaoDichNganHang')
              AND name IN (N'IX_GDNH_TaiKhoan_MaGiaoDichBank', N'UX_GDNH_TaiKhoan_MaGiaoDichBank')
        )
            CREATE UNIQUE INDEX UX_GDNH_TaiKhoan_MaGiaoDichBank
                ON dbo.GiaoDichNganHang(TaiKhoanNganHangLienKetId, MaGiaoDichBank);

        IF OBJECT_ID(N'dbo.LichSuDongBo', N'U') IS NULL
        BEGIN
            CREATE TABLE dbo.LichSuDongBo
            (
                Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_LichSuDongBo PRIMARY KEY,
                TaiKhoanNganHangLienKetId int NOT NULL,
                KichHoatBoi nvarchar(20) NOT NULL,
                TrangThai nvarchar(20) NOT NULL,
                BatDauUtc datetime2(0) NOT NULL,
                KetThucUtc datetime2(0) NULL,
                SoGiaoDichKiemTra int NOT NULL CONSTRAINT DF_LSDongBo_KiemTra DEFAULT (0),
                SoGiaoDichMoi int NOT NULL CONSTRAINT DF_LSDongBo_Moi DEFAULT (0),
                SoGiaoDichTrung int NOT NULL CONSTRAINT DF_LSDongBo_Trung DEFAULT (0),
                SoGiaoDichBoQua int NOT NULL CONSTRAINT DF_LSDongBo_BoQua DEFAULT (0),
                Loi nvarchar(1000) NULL,
                CONSTRAINT FK_LSDongBo_TaiKhoanLienKet FOREIGN KEY (TaiKhoanNganHangLienKetId)
                    REFERENCES dbo.TaiKhoanNganHangLienKet(Id)
            );
        END;

        IF NOT EXISTS
        (
            SELECT 1 FROM sys.indexes
            WHERE object_id = OBJECT_ID(N'dbo.LichSuDongBo')
              AND name = N'IX_LichSuDongBo_Account_Start'
        )
            CREATE INDEX IX_LichSuDongBo_Account_Start
                ON dbo.LichSuDongBo(TaiKhoanNganHangLienKetId, BatDauUtc DESC);

        IF OBJECT_ID(N'dbo.LichSuWebhook', N'U') IS NULL
        BEGIN
            CREATE TABLE dbo.LichSuWebhook
            (
                Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_LichSuWebhook PRIMARY KEY,
                TaiKhoanNganHangLienKetId int NULL,
                MaSuKien nvarchar(100) NOT NULL,
                Huong nvarchar(20) NOT NULL,
                MaGiaoDichBank nvarchar(100) NULL,
                TrangThai nvarchar(20) NOT NULL,
                ThoiGianUtc datetime2(0) NOT NULL,
                ChiTiet nvarchar(1000) NULL,
                CONSTRAINT FK_LichSuWebhook_TaiKhoanLienKet FOREIGN KEY (TaiKhoanNganHangLienKetId)
                    REFERENCES dbo.TaiKhoanNganHangLienKet(Id)
            );
        END;

        IF NOT EXISTS
        (
            SELECT 1 FROM sys.indexes
            WHERE object_id = OBJECT_ID(N'dbo.LichSuWebhook')
              AND name IN (N'IX_LichSuWebhook_MaSuKien', N'UX_LichSuWebhook_MaSuKien')
        )
            CREATE UNIQUE INDEX UX_LichSuWebhook_MaSuKien
                ON dbo.LichSuWebhook(MaSuKien);
        """);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseWhen(
    context => !(
        context.Request.Path.StartsWithSegments(
            "/api/banksim/webhook",
            StringComparison.OrdinalIgnoreCase) &&
        context.Connection.RemoteIpAddress is { } remoteIpAddress &&
        System.Net.IPAddress.IsLoopback(remoteIpAddress)),
    branch => branch.UseHttpsRedirection());
app.UseRouting();

app.UseSession();

app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();