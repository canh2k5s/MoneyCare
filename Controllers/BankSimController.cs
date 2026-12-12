using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MoneyCare.Data;
using MoneyCare.Models;
using MoneyCare.Services;

namespace MoneyCare.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class BankSimController : Controller
{
    private const string PendingLinkSessionKey = "PendingBankSimLink";
    private readonly MoneyCareContext _db;
    private readonly BankSimApiClient _bankApi;
    private readonly BankSimSyncService _syncService;
    private readonly ILogger<BankSimController> _logger;
    private readonly IConfiguration _configuration;

    public BankSimController(
        MoneyCareContext db,
        BankSimApiClient bankApi,
        BankSimSyncService syncService,
        ILogger<BankSimController> logger,
        IConfiguration configuration)
    {
        _db = db;
        _bankApi = bankApi;
        _syncService = syncService;
        _logger = logger;
        _configuration = configuration;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var userId = await GetCurrentUserId();
        if (!userId.HasValue)
            return RedirectToAction("Login", "Account");

        var accounts = await _db.TaiKhoanNganHangLienKet
            .AsNoTracking()
            .Include(link => link.LienKetNganHang)
            .Where(link => link.UserId == userId.Value && link.TrangThai == "Connected")
            .OrderByDescending(link => link.NgayLienKetUtc)
            .ToListAsync();

        var linkIds = accounts.Select(account => account.Id).ToArray();
        var syncHistory = await _db.LichSuDongBo
            .AsNoTracking()
            .Where(item => linkIds.Contains(item.TaiKhoanNganHangLienKetId))
            .OrderByDescending(item => item.BatDauUtc)
            .Take(20)
            .ToListAsync();

        return View(new BankSimLinkPageViewModel
        {
            Accounts = accounts,
            SyncHistory = syncHistory
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Authenticate(
        [Bind(Prefix = "Login")] BankSimLoginViewModel model)
    {
        var userId = await GetCurrentUserId();
        if (!userId.HasValue)
            return RedirectToAction("Login", "Account");

        if (!ModelState.IsValid)
            return await IndexWithModel(model);

        try
        {
            var token = await _bankApi.AuthenticateAsync(model);
            var pending = new BankSimPendingLink(
                userId.Value, token.AccessToken, token.ExpiresAtUtc, token.Account);
            HttpContext.Session.SetString(PendingLinkSessionKey, JsonSerializer.Serialize(pending));
            return RedirectToAction(nameof(Confirm));
        }
        catch (BankSimApiException ex)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
        }
        catch (HttpRequestException)
        {
            _logger.LogWarning("Cannot reach BankSim authentication endpoint.");
            ModelState.AddModelError(string.Empty, "Không kết nối được BankSim. Vui lòng thử lại sau.");
        }

        return await IndexWithModel(model);
    }

    [HttpGet]
    public async Task<IActionResult> Confirm()
    {
        var userId = await GetCurrentUserId();
        if (!userId.HasValue)
            return RedirectToAction("Login", "Account");

        var pending = GetPendingLink(userId.Value);
        if (pending == null)
        {
            TempData["Error"] = "Phiên xác thực BankSim đã hết hạn. Vui lòng xác thực lại.";
            return RedirectToAction(nameof(Index));
        }

        return View(pending);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmLink()
    {
        var userId = await GetCurrentUserId();
        if (!userId.HasValue)
            return RedirectToAction("Login", "Account");

        var pending = GetPendingLink(userId.Value);
        if (pending == null)
        {
            TempData["Error"] = "Phiên xác thực BankSim đã hết hạn. Vui lòng xác thực lại.";
            return RedirectToAction(nameof(Index));
        }

        try
        {
            var verifiedAccount = await _bankApi.ValidateLinkAsync(pending.AccessToken);
            if (verifiedAccount.AccountId != pending.Account.AccountId ||
                !string.Equals(
                    verifiedAccount.AccountNumber,
                    pending.Account.AccountNumber,
                    StringComparison.Ordinal))
            {
                TempData["Error"] = "Thông tin tài khoản BankSim không khớp. Không thể xác nhận liên kết.";
                return RedirectToAction(nameof(Index));
            }

            var provider = await _db.LienKetNganHang
                .FirstOrDefaultAsync(bank => bank.MaNganHang == "NOVABANK" && bank.DangHoatDong);
            if (provider == null)
            {
                TempData["Error"] = "Chưa cấu hình ngân hàng NovaBank trong MoneyCareDB. Hãy chạy script BankSimLinking.sql.";
                return RedirectToAction(nameof(Index));
            }

            var existing = await _db.TaiKhoanNganHangLienKet
                .FirstOrDefaultAsync(link =>
                    link.LienKetNganHangId == provider.Id &&
                    link.SoTaiKhoan == verifiedAccount.AccountNumber);
            if (existing != null && existing.UserId != userId.Value)
            {
                TempData["Error"] = "Tài khoản ngân hàng này không thể được liên kết với người dùng hiện tại.";
                return RedirectToAction(nameof(Index));
            }
            if (existing?.TrangThai == "Connected")
            {
                TempData["Error"] = "Tài khoản BankSim này đã được liên kết với tài khoản MoneyCare của bạn.";
                return RedirectToAction(nameof(Index));
            }

            var balance = await _bankApi.GetBalanceAsync(pending.AccessToken);
            var callbackUrl = _configuration["BankSim:WebhookUrl"]
                ?? "http://localhost:5158/api/banksim/webhook";
            var webhook = await _bankApi.RegisterWebhookAsync(pending.AccessToken, callbackUrl);
            if (existing == null)
            {
                existing = new TaiKhoanNganHangLienKet
                {
                    UserId = userId.Value,
                    LienKetNganHangId = provider.Id,
                    SoTaiKhoan = verifiedAccount.AccountNumber
                };
                _db.TaiKhoanNganHangLienKet.Add(existing);
            }

            existing.TenChuTaiKhoan = verifiedAccount.HolderName;
            existing.TrangThai = "Connected";
            existing.NgayLienKetUtc = DateTime.UtcNow;
            existing.TokenHetHanUtc = pending.ExpiresAtUtc;
            existing.SoDuKhaDung = balance.AvailableBalance;
            existing.CapNhatSoDuUtc = DateTime.UtcNow;
            existing.AccessTokenBaoVe = _bankApi.ProtectToken(pending.AccessToken);
            existing.MaDangKyWebhook = webhook.SubscriptionId;
            existing.WebhookSecretBaoVe = _bankApi.ProtectWebhookSecret(webhook.SigningSecret);
            await _db.SaveChangesAsync();

            HttpContext.Session.Remove(PendingLinkSessionKey);
            TempData["Success"] = "Đã xác thực và liên kết tài khoản BankSim với MoneyCare.";
            return RedirectToAction(nameof(Index));
        }
        catch (BankSimApiException ex)
        {
            TempData["Error"] = ex.Message;
        }
        catch (HttpRequestException)
        {
            _logger.LogWarning("Cannot reach BankSim while confirming a link.");
            TempData["Error"] = "Không kết nối được BankSim để xác nhận liên kết. Vui lòng thử lại.";
        }
        catch (DbUpdateException ex)
        {
            _logger.LogWarning(ex, "Database rejected a duplicate or invalid BankSim account link.");
            TempData["Error"] = "Không thể lưu liên kết. Tài khoản có thể đã được liên kết.";
        }

        return RedirectToAction(nameof(Confirm));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ManualSync(int id)
    {
        var userId = await GetCurrentUserId();
        if (!userId.HasValue)
            return RedirectToAction("Login", "Account");

        var ownsLink = await _db.TaiKhoanNganHangLienKet
            .AsNoTracking()
            .AnyAsync(item =>
                item.Id == id &&
                item.UserId == userId.Value &&
                item.TrangThai == "Connected");
        if (!ownsLink)
            return NotFound();

        var result = await _syncService.SyncAccountAsync(id, "Manual");
        TempData[result.Success ? "Success" : "Error"] = result.Message;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelLink()
    {
        var userId = await GetCurrentUserId();
        if (!userId.HasValue)
            return RedirectToAction("Login", "Account");

        var pending = GetPendingLink(userId.Value);
        HttpContext.Session.Remove(PendingLinkSessionKey);
        if (pending == null)
            return RedirectToAction(nameof(Index));

        try
        {
            await _bankApi.RevokeAsync(pending.AccessToken);
            TempData["Success"] = "Đã hủy xác nhận và thu hồi quyền truy cập BankSim.";
        }
        catch (BankSimApiException ex)
        {
            _logger.LogWarning("BankSim token revocation was rejected while cancelling link: {Message}", ex.Message);
            TempData["Error"] = "Đã hủy xác nhận liên kết, nhưng BankSim chưa xác nhận thu hồi token.";
        }
        catch (HttpRequestException)
        {
            _logger.LogWarning("Cannot reach BankSim while cancelling a pending link.");
            TempData["Error"] = "Đã hủy xác nhận liên kết; không kết nối được BankSim để thu hồi token.";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RefreshBalance(int id)
    {
        var userId = await GetCurrentUserId();
        if (!userId.HasValue)
            return RedirectToAction("Login", "Account");

        var link = await _db.TaiKhoanNganHangLienKet
            .FirstOrDefaultAsync(item =>
                item.Id == id &&
                item.UserId == userId.Value &&
                item.TrangThai == "Connected");
        if (link == null)
            return NotFound();

        try
        {
            var accessToken = _bankApi.UnprotectToken(link.AccessTokenBaoVe);
            var balance = await _bankApi.GetBalanceAsync(accessToken);
            link.SoDuKhaDung = balance.AvailableBalance;
            link.CapNhatSoDuUtc = DateTime.UtcNow;
            await _db.SaveChangesAsync();
            TempData["Success"] = "Đã cập nhật số dư từ BankSim.";
        }
        catch (BankSimApiException ex)
        {
            TempData["Error"] = ex.Message;
        }
        catch (HttpRequestException)
        {
            _logger.LogWarning("Cannot reach BankSim while refreshing a linked account balance.");
            TempData["Error"] = "Không kết nối được BankSim. Số dư chưa được cập nhật.";
        }
        catch (CryptographicException ex)
        {
            _logger.LogError(ex, "Could not decrypt a stored BankSim access token.");
            TempData["Error"] = "Không thể giải mã quyền truy cập BankSim. Hãy liên kết lại tài khoản.";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Transactions(int id)
    {
        var userId = await GetCurrentUserId();
        if (!userId.HasValue)
            return RedirectToAction("Login", "Account");

        var link = await _db.TaiKhoanNganHangLienKet
            .AsNoTracking()
            .FirstOrDefaultAsync(item =>
                item.Id == id &&
                item.UserId == userId.Value &&
                item.TrangThai == "Connected");
        if (link == null)
            return NotFound();

        try
        {
            var accessToken = _bankApi.UnprotectToken(link.AccessTokenBaoVe);
            ViewBag.AccountNumber = link.SoTaiKhoan;
            return View(await _bankApi.GetTransactionsAsync(accessToken));
        }
        catch (BankSimApiException ex)
        {
            TempData["Error"] = ex.Message;
        }
        catch (HttpRequestException)
        {
            _logger.LogWarning("Cannot reach BankSim while loading linked account transactions.");
            TempData["Error"] = "Không kết nối được BankSim để lấy lịch sử giao dịch.";
        }
        catch (CryptographicException ex)
        {
            _logger.LogError(ex, "Could not decrypt a stored BankSim access token.");
            TempData["Error"] = "Không thể giải mã quyền truy cập BankSim. Hãy liên kết lại tài khoản.";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Unlink(int id)
    {
        var userId = await GetCurrentUserId();
        if (!userId.HasValue)
            return RedirectToAction("Login", "Account");

        var link = await _db.TaiKhoanNganHangLienKet
            .FirstOrDefaultAsync(item =>
                item.Id == id &&
                item.UserId == userId.Value &&
                item.TrangThai == "Connected");
        if (link == null)
            return NotFound();

        var remoteRevoked = false;
        string? accessToken = null;
        try
        {
            accessToken = _bankApi.UnprotectToken(link.AccessTokenBaoVe);
        }
        catch (CryptographicException ex)
        {
            _logger.LogError(ex, "Could not decrypt a stored BankSim access token during unlink.");
        }

        if (accessToken != null)
        {
            if (!string.IsNullOrWhiteSpace(link.MaDangKyWebhook))
            {
                try
                {
                    await _bankApi.UnregisterWebhookAsync(accessToken);
                }
                catch (BankSimApiException ex)
                {
                    _logger.LogWarning("BankSim webhook unregistration was rejected: {Message}", ex.Message);
                }
                catch (HttpRequestException)
                {
                    _logger.LogWarning("Cannot reach BankSim while unregistering a linked account webhook.");
                }
            }

            try
            {
                await _bankApi.RevokeAsync(accessToken);
                remoteRevoked = true;
            }
            catch (BankSimApiException ex)
            {
                _logger.LogWarning("BankSim token revocation was rejected: {Message}", ex.Message);
            }
            catch (HttpRequestException)
            {
                _logger.LogWarning("Cannot reach BankSim while revoking a linked account token.");
            }
        }

        link.TrangThai = "Revoked";
        link.AccessTokenBaoVe = string.Empty;
        link.MaDangKyWebhook = null;
        link.WebhookSecretBaoVe = null;
        await _db.SaveChangesAsync();

        TempData[remoteRevoked ? "Success" : "Error"] = remoteRevoked
            ? "Đã hủy liên kết và thu hồi quyền truy cập BankSim."
            : "Đã hủy liên kết trong MoneyCare; không xác nhận được thu hồi token từ BankSim. Token có thể còn hiệu lực đến ngày hết hạn.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<int?> GetCurrentUserId()
    {
        var userId = HttpContext.Session.GetInt32("UserId");
        if (userId.HasValue &&
            await _db.NguoiDung.AsNoTracking().AnyAsync(user => user.UserId == userId.Value))
            return userId.Value;

        HttpContext.Session.Clear();
        return null;
    }

    private BankSimPendingLink? GetPendingLink(int userId)
    {
        var serialized = HttpContext.Session.GetString(PendingLinkSessionKey);
        if (string.IsNullOrWhiteSpace(serialized))
            return null;

        try
        {
            var pending = JsonSerializer.Deserialize<BankSimPendingLink>(serialized);
            return pending?.UserId == userId && pending.ExpiresAtUtc > DateTime.UtcNow
                ? pending
                : null;
        }
        catch (JsonException)
        {
            HttpContext.Session.Remove(PendingLinkSessionKey);
            return null;
        }
    }

    private async Task<IActionResult> IndexWithModel(BankSimLoginViewModel login)
    {
        var userId = HttpContext.Session.GetInt32("UserId");
        var accounts = userId.HasValue
            ? await _db.TaiKhoanNganHangLienKet
                .AsNoTracking()
                .Include(link => link.LienKetNganHang)
                .Where(link => link.UserId == userId.Value && link.TrangThai == "Connected")
                .OrderByDescending(link => link.NgayLienKetUtc)
                .ToListAsync()
            : new List<TaiKhoanNganHangLienKet>();
        var linkIds = accounts.Select(account => account.Id).ToArray();
        var syncHistory = await _db.LichSuDongBo
            .AsNoTracking()
            .Where(item => linkIds.Contains(item.TaiKhoanNganHangLienKetId))
            .OrderByDescending(item => item.BatDauUtc)
            .Take(20)
            .ToListAsync();

        return View("Index", new BankSimLinkPageViewModel
        {
            Login = login,
            Accounts = accounts,
            SyncHistory = syncHistory
        });
    }
}
