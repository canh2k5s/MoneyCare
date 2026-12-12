using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MoneyCare.Data;
using MoneyCare.Models;
using MoneyCare.Services;

namespace MoneyCare.Controllers;

[ApiController]
[Route("api/banksim/webhook")]
public sealed class BankSimWebhookController : ControllerBase
{
    private const int MaximumBodyBytes = 16 * 1024;
    private static readonly TimeSpan AllowedClockSkew = TimeSpan.FromMinutes(5);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly MoneyCareContext _db;
    private readonly BankSimApiClient _bankApi;
    private readonly BankSimSyncService _syncService;
    private readonly ILogger<BankSimWebhookController> _logger;

    public BankSimWebhookController(
        MoneyCareContext db,
        BankSimApiClient bankApi,
        BankSimSyncService syncService,
        ILogger<BankSimWebhookController> logger)
    {
        _db = db;
        _bankApi = bankApi;
        _syncService = syncService;
        _logger = logger;
    }

    [HttpPost]
    [RequestSizeLimit(MaximumBodyBytes)]
    public async Task<IActionResult> Receive(CancellationToken cancellationToken)
    {
        if (Request.ContentLength > MaximumBodyBytes)
            return BadRequest(ApiResponse<object>.Fail("payload_too_large", "Webhook vượt quá giới hạn kích thước."));

        var timestampHeader = Request.Headers["X-BankSim-Timestamp"].ToString();
        var signatureHeader = Request.Headers["X-BankSim-Signature"].ToString();
        if (!long.TryParse(timestampHeader, out var timestamp) ||
            timestamp < DateTimeOffset.UtcNow.ToUnixTimeSeconds() - (long)AllowedClockSkew.TotalSeconds ||
            timestamp > DateTimeOffset.UtcNow.ToUnixTimeSeconds() + (long)AllowedClockSkew.TotalSeconds)
            return Unauthorized(ApiResponse<object>.Fail("invalid_timestamp", "Timestamp webhook không hợp lệ hoặc đã hết hạn."));

        using var buffer = new MemoryStream();
        await Request.Body.CopyToAsync(buffer, cancellationToken);
        var body = buffer.ToArray();
        if (body.Length > MaximumBodyBytes)
            return BadRequest(ApiResponse<object>.Fail("payload_too_large", "Webhook vượt quá giới hạn kích thước."));

        BankSimWebhookEventDto? payload;
        try
        {
            payload = JsonSerializer.Deserialize<BankSimWebhookEventDto>(body, JsonOptions);
        }
        catch (JsonException)
        {
            return BadRequest(ApiResponse<object>.Fail("invalid_payload", "Nội dung webhook không đúng định dạng."));
        }

        if (payload == null ||
            !Guid.TryParseExact(payload.EventId, "N", out _) ||
            string.IsNullOrWhiteSpace(payload.AccountNumber) ||
            string.IsNullOrWhiteSpace(payload.ReferenceCode) ||
            payload.EventType != "transaction.completed")
            return BadRequest(ApiResponse<object>.Fail("invalid_payload", "Webhook thiếu thông tin sự kiện hợp lệ."));

        var linkedAccount = await _db.TaiKhoanNganHangLienKet
            .AsNoTracking()
            .FirstOrDefaultAsync(link =>
                link.SoTaiKhoan == payload.AccountNumber &&
                link.TrangThai == "Connected" &&
                link.WebhookSecretBaoVe != null,
                cancellationToken);
        if (linkedAccount == null)
            return Unauthorized(ApiResponse<object>.Fail("unknown_subscription", "Không tìm thấy đăng ký webhook hoạt động."));
        if (string.IsNullOrWhiteSpace(linkedAccount.WebhookSecretBaoVe))
            return Unauthorized(ApiResponse<object>.Fail("unknown_subscription", "Không tìm thấy khóa webhook hoạt động."));

        string signingSecret;
        string expectedSignature;
        try
        {
            signingSecret = _bankApi.UnprotectWebhookSecret(linkedAccount.WebhookSecretBaoVe);
            var signedPayload = Encoding.UTF8.GetBytes($"{timestampHeader}.{Encoding.UTF8.GetString(body)}");
            expectedSignature = Convert.ToHexString(
                HMACSHA256.HashData(Encoding.UTF8.GetBytes(signingSecret), signedPayload))
                .ToLowerInvariant();
        }
        catch (CryptographicException ex)
        {
            _logger.LogError(ex, "Unable to decrypt webhook secret for linked account {LinkId}.", linkedAccount.Id);
            return StatusCode(StatusCodes.Status500InternalServerError,
                ApiResponse<object>.Fail("webhook_configuration_error", "Không thể xác thực đăng ký webhook."));
        }

        const string signaturePrefix = "sha256=";
        if (!signatureHeader.StartsWith(signaturePrefix, StringComparison.OrdinalIgnoreCase))
            return Unauthorized(ApiResponse<object>.Fail("invalid_signature", "Chữ ký webhook không hợp lệ."));

        byte[] suppliedSignature;
        try
        {
            suppliedSignature = Convert.FromHexString(signatureHeader[signaturePrefix.Length..]);
        }
        catch (FormatException)
        {
            return Unauthorized(ApiResponse<object>.Fail("invalid_signature", "Chữ ký webhook không hợp lệ."));
        }

        var expectedBytes = Convert.FromHexString(expectedSignature);
        if (suppliedSignature.Length != expectedBytes.Length ||
            !CryptographicOperations.FixedTimeEquals(suppliedSignature, expectedBytes))
            return Unauthorized(ApiResponse<object>.Fail("invalid_signature", "Chữ ký webhook không hợp lệ."));

        var duplicate = await _db.LichSuWebhook
            .AsNoTracking()
            .AnyAsync(item => item.MaSuKien == payload.EventId, cancellationToken);
        if (duplicate)
            return Ok(ApiResponse<object>.Ok(new { received = true, duplicate = true }));

        var history = new LichSuWebhook
        {
            TaiKhoanNganHangLienKetId = linkedAccount.Id,
            MaSuKien = payload.EventId,
            Huong = "Received",
            MaGiaoDichBank = payload.ReferenceCode,
            TrangThai = "Processing",
            ThoiGianUtc = DateTime.UtcNow
        };
        _db.LichSuWebhook.Add(history);
        await _db.SaveChangesAsync(cancellationToken);

        try
        {
            var accessToken = _bankApi.UnprotectToken(linkedAccount.AccessTokenBaoVe);
            var transaction = await _bankApi.GetTransactionAsync(accessToken, payload.ReferenceCode);
            if (transaction.Status != "Completed" ||
                payload.Status != "Completed" ||
                transaction.ReferenceCode != payload.ReferenceCode)
            {
                history.TrangThai = "Ignored";
                history.ChiTiet = "Giao dịch chưa hoàn tất hoặc dữ liệu không khớp với BankSim.";
                await _db.SaveChangesAsync(cancellationToken);
                return Ok(ApiResponse<object>.Ok(new { received = true, synchronized = false }));
            }

            var outcome = await _syncService.SyncAccountAsync(linkedAccount.Id, "Webhook", cancellationToken);
            history.TrangThai = outcome.Success ? "Succeeded" : "Failed";
            history.ChiTiet = outcome.Message.Length <= 1000 ? outcome.Message : outcome.Message[..1000];
            await _db.SaveChangesAsync(cancellationToken);

            if (!outcome.Success)
                return StatusCode(StatusCodes.Status503ServiceUnavailable,
                    ApiResponse<object>.Fail("sync_failed", outcome.Message));

            return Ok(ApiResponse<object>.Ok(new
            {
                received = true,
                synchronized = true,
                imported = outcome.Imported,
                duplicates = outcome.Duplicates
            }));
        }
        catch (BankSimApiException ex)
        {
            history.TrangThai = "Failed";
            history.ChiTiet = ex.Message.Length <= 1000 ? ex.Message : ex.Message[..1000];
            await _db.SaveChangesAsync(cancellationToken);
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                ApiResponse<object>.Fail("bank_verification_failed", ex.Message));
        }
        catch (HttpRequestException)
        {
            _logger.LogWarning("Cannot verify webhook transaction with BankSim.");
            history.TrangThai = "Failed";
            history.ChiTiet = "Không kết nối được BankSim để xác thực giao dịch.";
            await _db.SaveChangesAsync(cancellationToken);
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                ApiResponse<object>.Fail("bank_unavailable", "Không kết nối được BankSim để xác thực giao dịch."));
        }
        catch (TaskCanceledException)
        {
            history.TrangThai = "Failed";
            history.ChiTiet = "BankSim không phản hồi trong thời gian cho phép.";
            await _db.SaveChangesAsync(cancellationToken);
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                ApiResponse<object>.Fail("bank_timeout", "BankSim không phản hồi trong thời gian cho phép."));
        }
        catch (CryptographicException ex)
        {
            _logger.LogError(ex, "Unable to decrypt access token for webhook transaction verification.");
            history.TrangThai = "Failed";
            history.ChiTiet = "Không thể giải mã access token BankSim.";
            await _db.SaveChangesAsync(cancellationToken);
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                ApiResponse<object>.Fail("bank_token_unavailable", "Hãy liên kết lại tài khoản BankSim."));
        }
    }
}
