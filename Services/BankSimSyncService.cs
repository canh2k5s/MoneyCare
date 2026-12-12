using System.Data;
using System.Security.Cryptography;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MoneyCare.Data;
using MoneyCare.Models;

namespace MoneyCare.Services;

public sealed record BankSimSyncOutcome(
    bool Success,
    int Imported,
    int Duplicates,
    int Skipped,
    string Message);

public sealed class BankSimSyncService
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, SemaphoreSlim> AccountLocks = new();
    private readonly MoneyCareContext _db;
    private readonly BankSimApiClient _bankApi;
    private readonly ILogger<BankSimSyncService> _logger;

    public BankSimSyncService(
        MoneyCareContext db,
        BankSimApiClient bankApi,
        ILogger<BankSimSyncService> logger)
    {
        _db = db;
        _bankApi = bankApi;
        _logger = logger;
    }

    public async Task<BankSimSyncOutcome> SyncAccountAsync(
        int linkedAccountId,
        string triggeredBy,
        CancellationToken cancellationToken = default)
    {
        var accountLock = AccountLocks.GetOrAdd(linkedAccountId, _ => new SemaphoreSlim(1, 1));
        await accountLock.WaitAsync(cancellationToken);
        try
        {
            return await SyncAccountCoreAsync(linkedAccountId, triggeredBy, cancellationToken);
        }
        finally
        {
            accountLock.Release();
        }
    }

    public async Task<IReadOnlyList<BankSimSyncOutcome>> SyncAllActiveAsync(
        CancellationToken cancellationToken = default)
    {
        var linkedAccountIds = await _db.TaiKhoanNganHangLienKet
            .AsNoTracking()
            .Where(link => link.TrangThai == "Connected")
            .Select(link => link.Id)
            .ToListAsync(cancellationToken);

        var results = new List<BankSimSyncOutcome>(linkedAccountIds.Count);
        foreach (var linkedAccountId in linkedAccountIds)
            results.Add(await SyncAccountAsync(linkedAccountId, "Automatic", cancellationToken));

        return results;
    }

    private async Task<BankSimSyncOutcome> SyncAccountCoreAsync(
        int linkedAccountId,
        string triggeredBy,
        CancellationToken cancellationToken)
    {
        var linkedAccount = await _db.TaiKhoanNganHangLienKet
            .AsNoTracking()
            .FirstOrDefaultAsync(link =>
                link.Id == linkedAccountId &&
                link.TrangThai == "Connected",
                cancellationToken);
        if (linkedAccount == null)
            return new(false, 0, 0, 0, "Tài khoản ngân hàng không tồn tại hoặc đã hủy liên kết.");

        var now = DateTime.UtcNow;
        var history = new LichSuDongBo
        {
            TaiKhoanNganHangLienKetId = linkedAccount.Id,
            KichHoatBoi = triggeredBy,
            TrangThai = "Processing",
            BatDauUtc = now
        };
        _db.LichSuDongBo.Add(history);
        await _db.SaveChangesAsync(cancellationToken);
        var historyId = history.Id;
        _db.ChangeTracker.Clear();

        var imported = 0;
        var duplicates = 0;
        var skipped = 0;
        var fetched = 0;
        try
        {
            var accessToken = _bankApi.UnprotectToken(linkedAccount.AccessTokenBaoVe);
            var balance = await _bankApi.GetBalanceAsync(accessToken);
            if (!string.Equals(balance.AccountNumber, linkedAccount.SoTaiKhoan, StringComparison.Ordinal))
                throw new BankSimApiException("Số tài khoản trả về từ BankSim không khớp liên kết.");

            var transactions = await _bankApi.GetTransactionsAsync(accessToken);
            foreach (var bankTransaction in transactions)
            {
                cancellationToken.ThrowIfCancellationRequested();
                fetched++;
                var result = await ImportTransactionAsync(
                    linkedAccount, bankTransaction, cancellationToken);
                if (result == ImportResult.Imported)
                    imported++;
                else if (result == ImportResult.Duplicate)
                    duplicates++;
                else
                    skipped++;
            }

            var trackedLink = await _db.TaiKhoanNganHangLienKet
                .FirstAsync(link => link.Id == linkedAccountId, cancellationToken);
            trackedLink.SoDuKhaDung = balance.AvailableBalance;
            trackedLink.CapNhatSoDuUtc = DateTime.UtcNow;
            trackedLink.LanDongBoCuoiUtc = DateTime.UtcNow;

            var trackedHistory = await _db.LichSuDongBo
                .FirstAsync(item => item.Id == historyId, cancellationToken);
            trackedHistory.TrangThai = "Succeeded";
            trackedHistory.KetThucUtc = DateTime.UtcNow;
            trackedHistory.SoGiaoDichKiemTra = fetched;
            trackedHistory.SoGiaoDichMoi = imported;
            trackedHistory.SoGiaoDichTrung = duplicates;
            trackedHistory.SoGiaoDichBoQua = skipped;
            await _db.SaveChangesAsync(cancellationToken);

            return new(true, imported, duplicates, skipped,
                $"Đồng bộ hoàn tất: {imported} mới, {duplicates} trùng, {skipped} bỏ qua.");
        }
        catch (BankSimApiException ex)
        {
            return await CompleteFailedRunAsync(historyId, fetched, imported, duplicates, skipped, ex.Message, cancellationToken);
        }
        catch (HttpRequestException)
        {
            return await CompleteFailedRunAsync(
                historyId, fetched, imported, duplicates, skipped,
                "Không kết nối được BankSim API.", cancellationToken);
        }
        catch (CryptographicException ex)
        {
            _logger.LogError(ex, "Unable to decrypt BankSim access token for linked account {LinkId}.", linkedAccountId);
            return await CompleteFailedRunAsync(
                historyId, fetched, imported, duplicates, skipped,
                "Không thể giải mã access token BankSim.", cancellationToken);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return await CompleteFailedRunAsync(
                historyId, fetched, imported, duplicates, skipped,
                "BankSim không phản hồi trong thời gian cho phép.", cancellationToken);
        }
        catch (DbUpdateException ex)
        {
            _logger.LogError(ex, "Could not persist BankSim sync data for linked account {LinkId}.", linkedAccountId);
            _db.ChangeTracker.Clear();
            return await CompleteFailedRunAsync(
                historyId, fetched, imported, duplicates, skipped,
                "Không thể lưu dữ liệu đồng bộ vào MoneyCareDB.", cancellationToken);
        }
        catch (SqlException ex)
        {
            _logger.LogError(ex, "Database error during BankSim sync for linked account {LinkId}.", linkedAccountId);
            _db.ChangeTracker.Clear();
            return await CompleteFailedRunAsync(
                historyId, fetched, imported, duplicates, skipped,
                "Có lỗi khi truy cập MoneyCareDB.", cancellationToken);
        }
    }

    private async Task<ImportResult> ImportTransactionAsync(
        TaiKhoanNganHangLienKet linkedAccount,
        BankSimTransactionDto transaction,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(transaction.ReferenceCode))
            return ImportResult.Skipped;

        await using var dbTransaction = await _db.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);

        var bankRecord = await _db.GiaoDichNganHang.FirstOrDefaultAsync(item =>
            item.TaiKhoanNganHangLienKetId == linkedAccount.Id &&
            item.MaGiaoDichBank == transaction.ReferenceCode,
            cancellationToken);

        if (bankRecord?.DaDongBo == true)
        {
            bankRecord.TrangThai = transaction.Status;
            await _db.SaveChangesAsync(cancellationToken);
            await dbTransaction.CommitAsync(cancellationToken);
            _db.ChangeTracker.Clear();
            return ImportResult.Duplicate;
        }

        var createdAtUtc = ToUtc(transaction.CreatedAt);
        if (bankRecord == null)
        {
            bankRecord = new GiaoDichNganHang
            {
                TaiKhoanNganHangLienKetId = linkedAccount.Id,
                MaGiaoDichBank = transaction.ReferenceCode
            };
            _db.GiaoDichNganHang.Add(bankRecord);
        }

        bankRecord.LoaiGiaoDich = transaction.Type;
        bankRecord.HuongGiaoDich = transaction.Direction;
        bankRecord.SoTien = transaction.Amount;
        bankRecord.DonViTien = transaction.Currency;
        bankRecord.DoiTac = transaction.CounterpartyName;
        bankRecord.NoiDung = transaction.Description;
        bankRecord.ThoiGianGiaoDichUtc = createdAtUtc;
        bankRecord.TrangThai = transaction.Status;

        if (!string.Equals(transaction.Status, "Completed", StringComparison.Ordinal))
        {
            bankRecord.DaDongBo = false;
            await _db.SaveChangesAsync(cancellationToken);
            await dbTransaction.CommitAsync(cancellationToken);
            _db.ChangeTracker.Clear();
            return ImportResult.Skipped;
        }

        if (transaction.Amount <= 0 ||
            (transaction.Direction != "Income" && transaction.Direction != "Expense"))
        {
            bankRecord.DaDongBo = false;
            await _db.SaveChangesAsync(cancellationToken);
            await dbTransaction.CommitAsync(cancellationToken);
            _db.ChangeTracker.Clear();
            return ImportResult.Skipped;
        }

        var existingLedger = await _db.GiaoDich
            .AsNoTracking()
            .FirstOrDefaultAsync(item =>
                item.UserId == linkedAccount.UserId &&
                item.NguonGiaoDich == "BankSim" &&
                item.MaThamChieuBank == transaction.ReferenceCode,
                cancellationToken);
        if (existingLedger != null)
        {
            bankRecord.DaDongBo = true;
            bankRecord.NgayDongBoUtc = DateTime.UtcNow;
            bankRecord.MaGiaoDichMoneyCare = existingLedger.MaGiaoDich;
            await _db.SaveChangesAsync(cancellationToken);
            await dbTransaction.CommitAsync(cancellationToken);
            _db.ChangeTracker.Clear();
            return ImportResult.Duplicate;
        }

        var category = await FindCategoryAsync(linkedAccount.UserId, transaction);
        var ledgerTransaction = new GiaoDich
        {
            UserId = linkedAccount.UserId,
            MaDanhMuc = category.Id,
            SoTien = transaction.Amount,
            NgayGiaoDich = createdAtUtc.ToLocalTime(),
            GhiChu = string.IsNullOrWhiteSpace(transaction.Description)
                ? $"Giao dịch {transaction.Type} từ BankSim"
                : transaction.Description,
            NguonGiaoDich = "BankSim",
            MaThamChieuBank = transaction.ReferenceCode
        };
        _db.GiaoDich.Add(ledgerTransaction);
        await _db.SaveChangesAsync(cancellationToken);

        bankRecord.DaDongBo = true;
        bankRecord.NgayDongBoUtc = DateTime.UtcNow;
        bankRecord.MaGiaoDichMoneyCare = ledgerTransaction.MaGiaoDich;
        await _db.SaveChangesAsync(cancellationToken);
        await dbTransaction.CommitAsync(cancellationToken);
        _db.ChangeTracker.Clear();
        return ImportResult.Imported;
    }

    private async Task<DanhMuc> FindCategoryAsync(int userId, BankSimTransactionDto transaction)
    {
        var categoryType = transaction.Direction == "Income" ? "Thu" : "Chi";
        var categories = await _db.DanhMuc
            .Where(category => category.UserId == userId && category.Loai == categoryType)
            .OrderBy(category => category.Id)
            .ToListAsync();

        var hintedCategory = categories.FirstOrDefault(category =>
            string.Equals(category.Ten.Trim(), transaction.CategoryHint.Trim(), StringComparison.OrdinalIgnoreCase));
        if (hintedCategory != null)
            return hintedCategory;

        var defaultName = categoryType == "Thu" ? "Thu nhập BankSim" : "Chi tiêu BankSim";
        var fallbackCategory = categories.FirstOrDefault(category =>
            string.Equals(category.Ten, defaultName, StringComparison.OrdinalIgnoreCase));
        if (fallbackCategory != null)
            return fallbackCategory;

        fallbackCategory = new DanhMuc
        {
            UserId = userId,
            Ten = defaultName,
            Loai = categoryType,
            Icon = "bank",
            Mau = categoryType == "Thu" ? "#16a34a" : "#dc2626"
        };
        _db.DanhMuc.Add(fallbackCategory);
        await _db.SaveChangesAsync();
        return fallbackCategory;
    }

    private async Task<BankSimSyncOutcome> CompleteFailedRunAsync(
        int historyId,
        int fetched,
        int imported,
        int duplicates,
        int skipped,
        string error,
        CancellationToken cancellationToken)
    {
        _logger.LogWarning("BankSim sync run {RunId} failed: {Error}", historyId, error);
        var history = await _db.LichSuDongBo.FirstAsync(item => item.Id == historyId, cancellationToken);
        history.TrangThai = "Failed";
        history.KetThucUtc = DateTime.UtcNow;
        history.SoGiaoDichKiemTra = fetched;
        history.SoGiaoDichMoi = imported;
        history.SoGiaoDichTrung = duplicates;
        history.SoGiaoDichBoQua = skipped;
        history.Loi = error.Length <= 1000 ? error : error[..1000];
        await _db.SaveChangesAsync(cancellationToken);
        return new(false, imported, duplicates, skipped, error);
    }

    private static DateTime ToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => TimeZoneInfo.ConvertTimeToUtc(value, TimeZoneInfo.Local)
    };

    private enum ImportResult
    {
        Imported,
        Duplicate,
        Skipped
    }
}
