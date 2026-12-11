using Microsoft.EntityFrameworkCore;
using MoneyCare.Data;
using MoneyCare.Models;
using System.Data;

namespace MoneyCare.Services;

public sealed class ThongBaoDto
{
    public int Id { get; set; }
    public string NoiDung { get; set; } = "";
    public int? LichId { get; set; }
    public DateTime? NgayDenHan { get; set; }
    public bool DaDoc { get; set; }
    public bool DaXacNhan { get; set; }
}
public sealed class GiaoDichDinhKyDto
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public int MaDanhMuc { get; set; }
    public string Ten { get; set; } = "";
    public decimal SoTien { get; set; }
    public string ChuKy { get; set; } = "";
    public DateTime NgayDenHan { get; set; }
    public int NgayGoc { get; set; }
    public bool HoatDong { get; set; }
}
public sealed class NhacNhoService(MoneyCareContext db)
{
    public static DateTime Today => DateTime.UtcNow.AddHours(7).Date;
    public async Task Scan(CancellationToken ct)
    {
        var today = Today;
        var start = new DateTime(today.Year,today.Month,1);
        var end = start.AddMonths(1);
        // Một câu SQL cố định, tham số hóa; unique key + khóa phạm vi chống trùng.
        await db.Database.ExecuteSqlInterpolatedAsync($@"
INSERT INTO dbo.ThongBao(UserId,Khoa,NoiDung,LichId,NgayDenHan)
SELECT l.UserId, CONCAT('L:',l.Id,':',CONVERT(char(8),l.NgayDenHan,112)),
 CONCAT(N'Đến hạn: ',l.Ten,N' — ',l.SoTien,N' đ'),l.Id,l.NgayDenHan
FROM dbo.GiaoDichDinhKy l JOIN dbo.DanhMuc d ON d.MaDanhMuc=l.MaDanhMuc AND d.UserId=l.UserId
WHERE l.HoatDong=1 AND l.NgayDenHan<={today} AND d.Loai IN(N'Thu',N'Chi')
AND NOT EXISTS(SELECT 1 FROM dbo.ThongBao t WITH(UPDLOCK,HOLDLOCK) WHERE t.UserId=l.UserId AND t.Khoa=CONCAT('L:',l.Id,':',CONVERT(char(8),l.NgayDenHan,112)));",ct);
        await db.Database.ExecuteSqlInterpolatedAsync($@"
;WITH spending AS (
 SELECT b.UserId,b.MaNganSach,b.HanMuc,d.TenDanhMuc,COALESCE(SUM(g.SoTien),0) AS Used
 FROM dbo.NganSach b JOIN dbo.DanhMuc d ON d.MaDanhMuc=b.MaDanhMuc AND d.UserId=b.UserId AND d.Loai=N'Chi'
 LEFT JOIN dbo.GiaoDich g ON g.UserId=b.UserId AND g.MaDanhMuc=b.MaDanhMuc AND g.NgayGiaoDich>={start} AND g.NgayGiaoDich<{end}
 WHERE b.Thang={today.Month} AND b.Nam={today.Year} AND b.HanMuc>0
 GROUP BY b.UserId,b.MaNganSach,b.HanMuc,d.TenDanhMuc
), alerts AS (
 SELECT *,CASE WHEN Used>=HanMuc THEN 100 ELSE 80 END AS Muc FROM spending WHERE Used>=HanMuc*0.8
)
INSERT INTO dbo.ThongBao(UserId,Khoa,NoiDung)
SELECT a.UserId,CONCAT('B:',a.MaNganSach,':',{today.Year},':',{today.Month},':',a.Muc),
 CONCAT(N'Ngân sách ',a.TenDanhMuc,N': ',a.Used,N' / ',a.HanMuc,N' đ. ',CASE WHEN a.Muc=100 THEN N'Đạt hoặc vượt giới hạn' ELSE N'Đã đạt ngưỡng 80%' END)
FROM alerts a WHERE NOT EXISTS(SELECT 1 FROM dbo.ThongBao t WITH(UPDLOCK,HOLDLOCK) WHERE t.UserId=a.UserId AND t.Khoa=CONCAT('B:',a.MaNganSach,':',{today.Year},':',{today.Month},':',a.Muc));",ct);
    }
    public async Task<bool> Confirm(int uid,int id,CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        // Khóa thông báo trước khi ghi giao dịch để chống xác nhận lặp.
        var notices = await db.Database.SqlQuery<ThongBaoDto>($@"SELECT Id,NoiDung,LichId,NgayDenHan,DaDoc,DaXacNhan FROM dbo.ThongBao WITH(UPDLOCK,HOLDLOCK) WHERE Id={id} AND UserId={uid}").ToListAsync(ct);
        var n=notices.SingleOrDefault();
        if(n is null || n.DaXacNhan || n.LichId is null || n.NgayDenHan is null || n.NgayDenHan.Value.Date>Today) return false;
        var schedules=await db.Database.SqlQuery<GiaoDichDinhKyDto>($@"SELECT Id,UserId,MaDanhMuc,Ten,SoTien,ChuKy,NgayDenHan,NgayGoc,HoatDong FROM dbo.GiaoDichDinhKy WITH(UPDLOCK,HOLDLOCK) WHERE Id={n.LichId.Value} AND UserId={uid}").ToListAsync(ct);
        var l=schedules.SingleOrDefault();
        if(l is null || !l.HoatDong || l.NgayDenHan.Date!=n.NgayDenHan.Value.Date) return false;
        if(!await db.DanhMuc.AnyAsync(d=>d.Id==l.MaDanhMuc && d.UserId==uid && (d.Loai=="Thu"||d.Loai=="Chi"),ct)) return false;
        db.GiaoDich.Add(new GiaoDich { UserId=uid,MaDanhMuc=l.MaDanhMuc,SoTien=l.SoTien,NgayGiaoDich=l.NgayDenHan.Date,GhiChu="Định kỳ: "+l.Ten });
        await db.SaveChangesAsync(ct);
        var next=l.NgayDenHan.AddDays(7);
        if(l.ChuKy=="Thang") { var m=l.NgayDenHan.AddMonths(1); next=new DateTime(m.Year,m.Month,Math.Min(l.NgayGoc,DateTime.DaysInMonth(m.Year,m.Month))); }
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.GiaoDichDinhKy SET NgayDenHan={next} WHERE Id={l.Id} AND UserId={uid}",ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.ThongBao SET DaDoc=1,DaXacNhan=1 WHERE Id={id} AND UserId={uid}",ct);
        await tx.CommitAsync(ct);
        return true;
    }
}
public sealed class NhacNhoBackgroundService(IServiceScopeFactory scopes, ILogger<NhacNhoBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while(!stoppingToken.IsCancellationRequested)
        {
            try { using var scope=scopes.CreateScope(); var db=scope.ServiceProvider.GetRequiredService<MoneyCareContext>(); await new NhacNhoService(db).Scan(stoppingToken); }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) { break; }
            catch(Exception ex) { logger.LogError(ex,"Nhắc nhở: lỗi kiểm tra thông báo"); }
            try { await Task.Delay(TimeSpan.FromMinutes(5),stoppingToken); } catch(OperationCanceledException) { break; }
        }
    }
}
