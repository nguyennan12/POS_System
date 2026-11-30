namespace POS.Infrastructure.Payments;

// TODO T58: obtain payment configuration from SystemConfigs through a dedicated abstraction.
public sealed class MomoOptions
{
    public string ApiBaseUrl { get; set; } = "https://test-payment.momo.vn/";
    public string PartnerCode { get; set; } = "";
    public string AccessKey { get; set; } = "";
    public string SecretKey { get; set; } = "";
    public string IpnUrl { get; set; } = "";
    public string RedirectUrl { get; set; } = "";
    public int ReplayToleranceSeconds { get; set; } = 300;
}

public sealed class SePayOptions
{
    public bool Enabled { get; set; }
    public string Mode { get; set; } = "Sandbox";
    public string BankCode { get; set; } = "";
    public string AccountNo { get; set; } = "";
    public string AccountName { get; set; } = "";
    public string ExpectedGateway { get; set; } = "";
    public string? WebhookAccountNo { get; set; }
    public string? SubAccount { get; set; }
    public string TransferPrefix { get; set; } = "";
    public string WebhookSecret { get; set; } = "";
    public string ApiToken { get; set; } = "";
    public bool ReconciliationEnabled { get; set; }
    public int ReconciliationIntervalSeconds { get; set; } = 60;
    public int RecoveryLookbackDays { get; set; } = 7;
    public string ApiBaseUrl => Mode == "Production" ? "https://userapi.sepay.vn/v2/" : "https://userapi-sandbox.sepay.vn/v2/";
    public bool IsConfigured => Enabled && Mode is "Sandbox" or "Production"
        && !string.IsNullOrWhiteSpace(BankCode) && !string.IsNullOrWhiteSpace(AccountNo)
        && !string.IsNullOrWhiteSpace(AccountName) && !string.IsNullOrWhiteSpace(ExpectedGateway)
        && !string.IsNullOrWhiteSpace(WebhookSecret);
}
