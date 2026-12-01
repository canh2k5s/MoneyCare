using Microsoft.EntityFrameworkCore;
using MoneyCare.Data;
using MoneyCare.Services;

var builder = WebApplication.CreateBuilder(args);

// Đăng ký MVC
builder.Services.AddControllersWithViews();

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
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseSession();

app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();