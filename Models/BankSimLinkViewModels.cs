using System.ComponentModel.DataAnnotations;

namespace MoneyCare.Models;

public sealed class BankSimLoginViewModel
{
    [Required(ErrorMessage = "Vui lòng nhập tên đăng nhập BankSim.")]
    [StringLength(100)]
    public string Username { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập mật khẩu BankSim.")]
    [StringLength(500)]
    public string Password { get; set; } = string.Empty;
}

public sealed class BankSimLinkPageViewModel
{
    public BankSimLoginViewModel Login { get; set; } = new();
    public List<TaiKhoanNganHangLienKet> Accounts { get; set; } = new();
    public List<LichSuDongBo> SyncHistory { get; set; } = new();
}

public sealed record BankSimAccountDto(
    int AccountId,
    string AccountNumber,
    string HolderName,
    string Currency,
    string Status);

public sealed record BankSimTokenDto(
    string AccessToken,
    string TokenType,
    DateTime ExpiresAtUtc,
    BankSimAccountDto Account);

public sealed record BankSimBalanceDto(
    string AccountNumber,
    decimal AvailableBalance,
    string Currency,
    DateTime RetrievedAtUtc);

public sealed record BankSimTransactionDto(
    string ReferenceCode,
    string Type,
    string Direction,
    decimal Amount,
    string Currency,
    string CategoryHint,
    string CounterpartyName,
    string Description,
    DateTime CreatedAt,
    string Status);

public sealed record BankSimApiError(string Code, string Message);

public sealed record ApiResponse<T>(bool Success, T? Data, BankSimApiError? Error)
{
    public static ApiResponse<T> Ok(T data) => new(true, data, null);
    public static ApiResponse<T> Fail(string code, string message) =>
        new(false, default, new BankSimApiError(code, message));
}

public sealed record BankSimApiResponse<T>(bool Success, T? Data, BankSimApiError? Error);

public sealed record BankSimWebhookRegistrationDto(
    string SubscriptionId,
    string SigningSecret,
    string CallbackUrl);

public sealed record BankSimWebhookEventDto(
    string EventId,
    string EventType,
    string AccountNumber,
    string ReferenceCode,
    string Status,
    DateTime OccurredAtUtc);

public sealed record BankSimPendingLink(
    int UserId,
    string AccessToken,
    DateTime ExpiresAtUtc,
    BankSimAccountDto Account);
