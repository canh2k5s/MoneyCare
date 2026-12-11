using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using MoneyCare.Data;

namespace MoneyCare.Services;

public sealed class TroLyTaiChinhService(MoneyCareContext db)
{
    public static string Normalize(string s) => string.Concat(s.ToLowerInvariant().Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)).Replace('đ','d');
    static string Money(decimal n) => n.ToString("N0", CultureInfo.GetCultureInfo("vi-VN")) + " đ";
    static string Percent(decimal a, decimal b) => b == 0 ? "không xác định" : (100*a/b).ToString("0.##", CultureInfo.GetCultureInfo("vi-VN")) + "%";
    public async Task<string> Answer(int uid, string question, CancellationToken ct)
    {
        var q = Normalize(question);
        bool Has(params string[] words) => words.Any(w => q.Contains(w, StringComparison.Ordinal));
        var today = NhacNhoService.Today;
        var month = new DateTime(today.Year,today.Month,1);
        var week = today.AddDays(-((7+(int)today.DayOfWeek-1)%7));
        var (start,end) = Has("hom qua") ? (today.AddDays(-1),today) : Has("hom nay") ? (today,today.AddDays(1)) : Has("tuan truoc") ? (week.AddDays(-7),week) : Has("tuan") ? (week,week.AddDays(7)) : Has("thang truoc") ? (month.AddMonths(-1),month) : Has("tat ca","toan bo") ? (DateTime.MinValue,DateTime.MaxValue) : (month,month.AddMonths(1));
        var ledger = from g in db.GiaoDich.AsNoTracking() join d in db.DanhMuc.AsNoTracking() on g.MaDanhMuc equals d.Id where g.UserId == uid && d.UserId == uid select new {g.SoTien,g.NgayGiaoDich,g.MaDanhMuc,d.Ten,d.Loai};
        var rows = await ledger.Where(x=>x.NgayGiaoDich>=start && x.NgayGiaoDich<end).ToListAsync(ct);
        var income = rows.Where(x=>x.Loai=="Thu").Sum(x=>x.SoTien);
        var expense = rows.Where(x=>x.Loai=="Chi").Sum(x=>x.SoTien);
        var cats = rows.Where(x=>x.Loai=="Chi").GroupBy(x=>new {x.MaDanhMuc,x.Ten}).Select(g=>new {g.Key.MaDanhMuc,g.Key.Ten,Total=g.Sum(x=>x.SoTien)}).OrderByDescending(x=>x.Total).ToList();
        var period = start == DateTime.MinValue ? "Toàn bộ thời gian" : $"{start:dd/MM/yyyy} – {end.AddDays(-1):dd/MM/yyyy}";
        var goals = await db.MucTieuTietKiem.AsNoTracking().Where(x=>x.UserId==uid).ToListAsync(ct);
        var saved = goals.Sum(x=>x.SoTienHienTai);
        async Task<string> Budget(DateTime m) {
            var next=m.AddMonths(1);
            var budgets=await (from b in db.NganSach.AsNoTracking() join d in db.DanhMuc.AsNoTracking() on b.MaDanhMuc equals d.Id where b.UserId==uid && d.UserId==uid && d.Loai=="Chi" && b.Thang==m.Month && b.Nam==m.Year select new {b.MaDanhMuc,b.HanMuc,d.Ten}).ToListAsync(ct);
            var spending=await ledger.Where(x=>x.Loai=="Chi" && x.NgayGiaoDich>=m && x.NgayGiaoDich<next).GroupBy(x=>x.MaDanhMuc).Select(g=>new {Id=g.Key,Total=g.Sum(x=>x.SoTien)}).ToDictionaryAsync(x=>x.Id,x=>x.Total,ct);
            return budgets.Count==0 ? "Chưa thiết lập ngân sách." : string.Join("\n",budgets.Select(b=>{var used=spending.GetValueOrDefault(b.MaDanhMuc); var status=b.HanMuc<=0?"Hạn mức không hợp lệ":used>=b.HanMuc?"Đạt/vượt giới hạn":used>=b.HanMuc*.8m?"Cảnh báo 80%":"Bình thường";return $"{b.Ten}: {Money(used)}/{Money(b.HanMuc)} ({Percent(used,b.HanMuc)}); còn {Money(b.HanMuc-used)} — {status}";}));
        }
        string Goals()=> goals.Count==0?"Chưa có mục tiêu tiết kiệm.":string.Join("\n",goals.Select(g=>$"{g.TenMucTieu}: {Money(g.SoTienHienTai)}/{Money(g.SoTienMucTieu)} ({Percent(g.SoTienHienTai,g.SoTienMucTieu)}); còn thiếu {Money(Math.Max(0,g.SoTienMucTieu-g.SoTienHienTai))}; {g.TrangThai}"));
        string Categories()=>cats.Count==0?"Không có giao dịch chi.":string.Join("\n",cats.Select(c=>$"{c.Ten}: {Money(c.Total)} ({Percent(c.Total,expense)})"));
        if(Has("so sanh","tang giam","bien dong")) {
            var data=await ledger.Where(x=>x.Loai=="Chi" && x.NgayGiaoDich>=month.AddMonths(-1) && x.NgayGiaoDich<month.AddMonths(1)).ToListAsync(ct);
            var prev=data.Where(x=>x.NgayGiaoDich<month).Sum(x=>x.SoTien); var current=data.Where(x=>x.NgayGiaoDich>=month).Sum(x=>x.SoTien);
            var changes=data.GroupBy(x=>new{x.MaDanhMuc,x.Ten}).Select(g=>new {g.Key.Ten,Delta=g.Sum(x=>x.NgayGiaoDich>=month?x.SoTien:-x.SoTien)}).OrderByDescending(x=>Math.Abs(x.Delta));
            return $"Tháng này: {Money(current)}\nTháng trước: {Money(prev)}\nChênh lệch: {Money(current-prev)} ({Percent(current-prev,prev)})\nBiến động danh mục:\n"+string.Join("\n",changes.Select(x=>$"{x.Ten}: {Money(x.Delta)}"));
        }
        if(Has("bao cao","tong hop","tinh hinh")) return $"{period}\nThu: {Money(income)}\nChi: {Money(expense)}\nThu trừ chi: {Money(income-expense)}\nDanh mục chi (cao nhất đứng đầu):\n{Categories()}\nNgân sách tháng hiện tại:\n{await Budget(month)}\nTiết kiệm:\n{Goals()}";
        if(Has("ngan sach","han muc")) return await Budget(Has("thang truoc")?month.AddMonths(-1):month);
        if(Has("tiet kiem","muc tieu")) return $"Tổng tiền đang giữ: {Money(saved)}\n{Goals()}";
        if(Has("so du","con bao nhieu tien","con lai bao nhieu")) {var balance=await ledger.Where(x=>x.Loai=="Thu"||x.Loai=="Chi").SumAsync(x=>(decimal?)(x.Loai=="Thu"?x.SoTien:-x.SoTien),ct)??0;return $"Số dư khả dụng: {Money(balance-saved)} (đã trừ tiền giữ trong mục tiêu tiết kiệm).";}
        if(Has("danh muc","nhieu nhat","ton tien")) return period+"\n"+Categories();
        if(Has("thu chi","thu va chi")) return $"{period}\nThu: {Money(income)}\nChi: {Money(expense)}";
        if(Has("thu nhap","tong thu","kiem duoc")) return $"{period}: Tổng thu {Money(income)}.";
        if(Has("chi","tieu")) return $"{period}: Tổng chi {Money(expense)}.";
        return "Chưa nhận diện được câu hỏi. Hãy hỏi về thu nhập, chi tiêu, số dư, danh mục, ngân sách, tiết kiệm hoặc báo cáo tuần/tháng.";
    }
}
