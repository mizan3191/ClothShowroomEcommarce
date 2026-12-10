using ClothShowroom.Domain.Enums;

namespace ClothShowroom.Common;

/// <summary>
/// Display helpers for payment methods. Storefront speaks in customer terms
/// ("Cash on Delivery", "bKash") while staff screens keep short ledger names.
/// </summary>
public static class PaymentLabels
{
    public static string Customer(PaymentMethod method) => method switch
    {
        PaymentMethod.Cash => "Cash on Delivery",
        PaymentMethod.Bkash => "bKash",
        PaymentMethod.Nagad => "Nagad",
        PaymentMethod.Card => "Card",
        PaymentMethod.MobileBanking => "Mobile Banking",
        PaymentMethod.BankTransfer => "Bank Transfer",
        _ => method.ToString()
    };

    public static string Staff(PaymentMethod method) => method switch
    {
        PaymentMethod.Cash => "Cash",
        PaymentMethod.Bkash => "bKash",
        PaymentMethod.Nagad => "Nagad",
        PaymentMethod.Card => "Card",
        PaymentMethod.MobileBanking => "Mobile banking",
        PaymentMethod.BankTransfer => "Bank transfer",
        _ => method.ToString()
    };

    /// <summary>True for the two mobile-wallet methods that need a TrxID.</summary>
    public static bool IsOnline(PaymentMethod method) =>
        method is PaymentMethod.Bkash or PaymentMethod.Nagad;

    /// <summary>Brand accent used by chips and badges.</summary>
    public static string BrandClass(PaymentMethod method) => method switch
    {
        PaymentMethod.Bkash => "bkash",
        PaymentMethod.Nagad => "nagad",
        PaymentMethod.Cash => "cod",
        _ => "other"
    };
}

/// <summary>
/// Merchant receiving numbers for the manual bKash/Nagad "send money" flow.
/// Change these in appsettings.json under "Payments".
/// </summary>
public sealed class PaymentSettings
{
    public string BkashNumber { get; set; } = "01700-000000";
    public string NagadNumber { get; set; } = "01800-000000";
    public string MerchantName { get; set; } = "Clothique";

    public string NumberFor(PaymentMethod method) => method switch
    {
        PaymentMethod.Bkash => BkashNumber,
        PaymentMethod.Nagad => NagadNumber,
        _ => ""
    };
}

/// <summary>
/// Hosted payment gateway configuration (bKash Tokenized Checkout + Nagad).
/// Mode: "Simulation" (no credentials, local mock page), "Sandbox" or "Live".
/// </summary>
public sealed class PaymentGatewaySettings
{
    public string Mode { get; set; } = "Simulation";
    /// <summary>Public site origin used for gateway callbacks, e.g. https://shop.example.com</summary>
    public string PublicBaseUrl { get; set; } = "";
    public BkashGatewaySettings Bkash { get; set; } = new();
    public NagadGatewaySettings Nagad { get; set; } = new();

    public bool IsSimulation => Mode.Equals("Simulation", StringComparison.OrdinalIgnoreCase);

    public bool IsLive => Mode.Equals("Live", StringComparison.OrdinalIgnoreCase);

    public string BaseUrl(string fallback) =>
        string.IsNullOrWhiteSpace(PublicBaseUrl) ? fallback.TrimEnd('/') : PublicBaseUrl.TrimEnd('/');

    public bool BkashConfigured =>
        !string.IsNullOrWhiteSpace(Bkash.AppKey) &&
        !string.IsNullOrWhiteSpace(Bkash.AppSecret) &&
        !string.IsNullOrWhiteSpace(Bkash.Username) &&
        !string.IsNullOrWhiteSpace(Bkash.Password);

    public bool NagadConfigured =>
        !string.IsNullOrWhiteSpace(Nagad.MerchantId) &&
        !string.IsNullOrWhiteSpace(Nagad.MerchantPrivateKey) &&
        !string.IsNullOrWhiteSpace(Nagad.NagadPublicKey);
}

public sealed class BkashGatewaySettings
{
    public string BaseUrl { get; set; } = "https://tokenized.sandbox.bka.sh/v1.2.0-beta";
    public string AppKey { get; set; } = "";
    public string AppSecret { get; set; } = "";
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
    public string TokenPath { get; set; } = "/tokenized/checkout/token/grant";
    public string CreatePath { get; set; } = "/tokenized/checkout/create";
    public string ExecutePath { get; set; } = "/tokenized/checkout/execute";
    public string QueryPath { get; set; } = "/tokenized/checkout/payment/status";
}

public sealed class NagadGatewaySettings
{
    public string BaseUrl { get; set; } = "http://sandbox.mynagad.com:10080/remote-payment-gateway-1.0";
    public string MerchantId { get; set; } = "";
    public string MerchantNumber { get; set; } = "";
    /// <summary>PEM or base64 RSA private key (PKCS#8). Keep this in user-secrets / env vars.</summary>
    public string MerchantPrivateKey { get; set; } = "";
    /// <summary>PEM or base64 RSA public key issued by Nagad.</summary>
    public string NagadPublicKey { get; set; } = "";
    public string ApiVersion { get; set; } = "v-0.2.0";
}

