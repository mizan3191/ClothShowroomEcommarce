using System.Globalization;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ClothShowroom.Common;
using ClothShowroom.DataAccess.Interfaces;
using ClothShowroom.Domain.Entities;
using ClothShowroom.Domain.Enums;
using Microsoft.Extensions.Options;

namespace ClothShowroom.Web.Services;

/// <summary>
/// Owns the hosted payment-gateway flows (bKash Tokenized Checkout and Nagad
/// Remote Payment Gateway). When no merchant credentials are configured the
/// service falls back to a local simulation page so checkout can be demonstrated.
/// </summary>
public class PaymentGatewayService
{
    private readonly IHttpClientFactory _http;
    private readonly IOrderManager _orders;
    private readonly PaymentGatewaySettings _settings;
    private readonly BkashTokenCache _bkashToken;
    private readonly ILogger<PaymentGatewayService> _logger;

    public PaymentGatewayService(
        IHttpClientFactory http,
        IOrderManager orders,
        IOptions<PaymentGatewaySettings> settings,
        BkashTokenCache bkashToken,
        ILogger<PaymentGatewayService> logger)
    {
        _http = http;
        _orders = orders;
        _settings = settings.Value;
        _bkashToken = bkashToken;
        _logger = logger;
    }

    /// <summary>Hosted gateway is used for online methods unless mode is "Manual".</summary>
    public bool GatewayEnabled => !_settings.Mode.Equals("Manual", StringComparison.OrdinalIgnoreCase);

    public bool UsesGateway(PaymentMethod method) =>
        GatewayEnabled && PaymentLabels.IsOnline(method);

    public bool Simulation => _settings.IsSimulation;

    /// <summary>Starts a hosted payment and returns the URL the shopper must be redirected to.</summary>
    public async Task<(string? Url, string? Error)> StartAsync(Order order, string? clientIp)
    {
        if (!UsesGateway(order.RequestedPaymentMethod))
            return (null, "Online payment is not enabled.");

        try
        {
            if (_settings.IsSimulation)
                return (await StartSimulationAsync(order), null);

            return order.RequestedPaymentMethod switch
            {
                PaymentMethod.Bkash => await StartBkashAsync(order),
                PaymentMethod.Nagad => await StartNagadAsync(order, clientIp),
                _ => (null, "Unsupported payment method.")
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Payment gateway start failed for order {OrderId}", order.Id);
            return (null, "Payment gateway is temporarily unavailable. Please try again.");
        }
    }

    private async Task<string> StartSimulationAsync(Order order)
    {
        var id = $"SIM-{order.Id}-{Guid.NewGuid():N}"[..28].ToUpperInvariant();
        await _orders.SetGatewayPaymentIdAsync(order.Id, id);
        return $"/payment/simulate/{order.Id}";
    }

    private async Task<(string? Url, string? Error)> StartBkashAsync(Order order)
    {
        if (!_settings.BkashConfigured)
            return (null, "bKash is not configured yet. Please use Cash on Delivery or contact the showroom.");

        var token = await _bkashToken.GetTokenAsync(_http, _settings.Bkash, _logger);
        if (string.IsNullOrWhiteSpace(token))
            return (null, "bKash is temporarily unavailable. Please try again.");

        var baseUrl = _settings.Bkash.BaseUrl.TrimEnd('/');
        var callback = $"{CallbackBase()}/payment/bkash/callback?orderId={order.Id}";

        using var req = new HttpRequestMessage(HttpMethod.Post, baseUrl + _settings.Bkash.CreatePath);
        req.Headers.TryAddWithoutValidation("Authorization", token);
        req.Headers.TryAddWithoutValidation("X-APP-Key", _settings.Bkash.AppKey);
        req.Content = JsonContent.Create(new
        {
            mode = "0011",
            payerReference = string.IsNullOrWhiteSpace(order.ContactPhone) ? "01700000000" : order.ContactPhone,
            callbackURL = callback,
            amount = order.TotalAmount.ToString("0.00", CultureInfo.InvariantCulture),
            currency = "BDT",
            intent = "sale",
            merchantInvoiceNumber = order.OrderNumber
        });

        using var res = await _http.CreateClient("gateway").SendAsync(req);
        var body = await res.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        var statusCode = Str(root, "statusCode");
        if (!res.IsSuccessStatusCode || statusCode is not (null or "0000"))
            return (null, "bKash could not start the payment: " + (Str(root, "statusMessage") ?? "unknown error"));

        var paymentId = Str(root, "paymentID");
        var bkashUrl = Str(root, "bkashURL");
        if (string.IsNullOrWhiteSpace(paymentId) || string.IsNullOrWhiteSpace(bkashUrl))
            return (null, "bKash did not return a payment link.");

        await _orders.SetGatewayPaymentIdAsync(order.Id, paymentId);
        return (bkashUrl, null);
    }

    private async Task<(string? Url, string? Error)> StartNagadAsync(Order order, string? clientIp)
    {
        if (!_settings.NagadConfigured)
            return (null, "Nagad is not configured yet. Please use Cash on Delivery or contact the showroom.");

        var nagad = _settings.Nagad;
        var baseUrl = nagad.BaseUrl.TrimEnd('/');
        var dhakaTime = BangladeshNow().ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
        var challenge = Convert.ToHexString(RandomNumberGenerator.GetBytes(20)).ToLowerInvariant();
        var nagadOrderId = $"{order.OrderNumber}-{order.Id}";

        using var merchantKey = RsaKeys.Private(nagad.MerchantPrivateKey);
        using var nagadKey = RsaKeys.Public(nagad.NagadPublicKey);

        var initPlain = JsonSerializer.Serialize(new
        {
            merchantId = nagad.MerchantId,
            datetime = dhakaTime,
            orderId = nagadOrderId,
            challenge
        });
        var initEncrypted = Convert.ToBase64String(nagadKey.Encrypt(Encoding.UTF8.GetBytes(initPlain), RSAEncryptionPadding.Pkcs1));
        var initSignature = Convert.ToBase64String(merchantKey.SignData(Encoding.UTF8.GetBytes(initPlain), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));

        var initUrl = $"{baseUrl}/api/dfs/check-out/initialize/{Uri.EscapeDataString(nagad.MerchantId)}/{Uri.EscapeDataString(nagadOrderId)}";
        using var initReq = new HttpRequestMessage(HttpMethod.Post, initUrl);
        NagadHeaders(initReq, nagad, clientIp);
        initReq.Content = JsonContent.Create(new
        {
            accountNumber = string.IsNullOrWhiteSpace(nagad.MerchantNumber) ? order.ContactPhone : nagad.MerchantNumber,
            dateTime = dhakaTime,
            sensitiveData = initEncrypted,
            signature = initSignature
        });

        using var initRes = await _http.CreateClient("gateway").SendAsync(initReq);
        var initBody = await initRes.Content.ReadAsStringAsync();
        if (!initRes.IsSuccessStatusCode)
            return (null, "Nagad could not start the checkout.");

        using var initDoc = JsonDocument.Parse(initBody);
        var initRoot = initDoc.RootElement;
        var encResponse = Str(initRoot, "sensitiveData");
        if (string.IsNullOrWhiteSpace(encResponse))
            return (null, "Nagad did not return a payment reference.");

        var initPlainResponse = Encoding.UTF8.GetString(merchantKey.Decrypt(Convert.FromBase64String(encResponse), RSAEncryptionPadding.Pkcs1));
        using var initData = JsonDocument.Parse(initPlainResponse);
        var paymentReferenceId = Str(initData.RootElement, "paymentReferenceId");
        var responseChallenge = Str(initData.RootElement, "challenge");
        if (string.IsNullOrWhiteSpace(paymentReferenceId))
            return (null, "Nagad did not return a payment reference.");
        if (!string.IsNullOrWhiteSpace(responseChallenge) &&
            !string.Equals(responseChallenge, challenge, StringComparison.Ordinal))
            return (null, "Nagad security check failed. Please try again.");

        var completePlain = JsonSerializer.Serialize(new
        {
            merchantId = nagad.MerchantId,
            orderId = nagadOrderId,
            amount = order.TotalAmount.ToString("0.00", CultureInfo.InvariantCulture),
            currencyCode = "050",
            challenge = responseChallenge ?? challenge
        });
        var completeEncrypted = Convert.ToBase64String(nagadKey.Encrypt(Encoding.UTF8.GetBytes(completePlain), RSAEncryptionPadding.Pkcs1));
        var completeSignature = Convert.ToBase64String(merchantKey.SignData(Encoding.UTF8.GetBytes(completePlain), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));

        var completeUrl = $"{baseUrl}/api/dfs/check-out/complete/{Uri.EscapeDataString(paymentReferenceId)}";
        using var completeReq = new HttpRequestMessage(HttpMethod.Post, completeUrl);
        NagadHeaders(completeReq, nagad, clientIp);
        completeReq.Content = JsonContent.Create(new
        {
            sensitiveData = completeEncrypted,
            signature = completeSignature,
            merchantCallbackURL = $"{CallbackBase()}/payment/nagad/callback?orderId={order.Id}"
        });

        using var completeRes = await _http.CreateClient("gateway").SendAsync(completeReq);
        var completeBody = await completeRes.Content.ReadAsStringAsync();
        if (!completeRes.IsSuccessStatusCode)
            return (null, "Nagad could not start the checkout.");

        using var completeDoc = JsonDocument.Parse(completeBody);
        var callbackUrl = Str(completeDoc.RootElement, "callBackUrl");
        if (string.IsNullOrWhiteSpace(callbackUrl))
            return (null, "Nagad did not return a payment link.");

        await _orders.SetGatewayPaymentIdAsync(order.Id, paymentReferenceId);
        return (callbackUrl, null);
    }

    /// <summary>Called from the bKash/Nagad callback after the shopper returns.</summary>
    public async Task<(bool Paid, string Status, string Message)> CompleteAsync(
        int orderId, PaymentMethod method, IQueryCollection query, string? clientIp)
    {
        var order = await _orders.GetAsync(orderId);
        if (order is null) return (false, "notfound", "Order not found.");

        try
        {
            return method switch
            {
                PaymentMethod.Bkash => await CompleteBkashAsync(order, query),
                PaymentMethod.Nagad => await CompleteNagadAsync(order, query, clientIp),
                _ => (false, "invalid", "Unsupported payment method.")
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Gateway callback failed for order {OrderId}", orderId);
            return (false, "error", "Payment verification failed.");
        }
    }

    private async Task<(bool Paid, string Status, string Message)> CompleteBkashAsync(Order order, IQueryCollection query)
    {
        var paymentId = query["paymentID"].ToString();
        var status = query["status"].ToString();

        if (string.IsNullOrWhiteSpace(paymentId))
            paymentId = order.GatewayPaymentId;
        if (string.IsNullOrWhiteSpace(paymentId))
            return (false, "invalid", "Missing bKash payment id.");

        // The callback belongs to this order only.
        if (!string.Equals(order.GatewayPaymentId, paymentId, StringComparison.Ordinal))
            return (false, "invalid", "Payment does not match this order.");

        if (status is "cancel" or "cancelled")
            return (false, "cancel", "Payment was cancelled.");
        if (status is "failure" or "failed")
            return (false, "failed", "Payment failed at bKash.");

        var token = await _bkashToken.GetTokenAsync(_http, _settings.Bkash, _logger);
        if (string.IsNullOrWhiteSpace(token))
            return (false, "error", "bKash is temporarily unavailable.");

        var baseUrl = _settings.Bkash.BaseUrl.TrimEnd('/');
        using var req = new HttpRequestMessage(HttpMethod.Post, baseUrl + _settings.Bkash.ExecutePath);
        req.Headers.TryAddWithoutValidation("Authorization", token);
        req.Headers.TryAddWithoutValidation("X-APP-Key", _settings.Bkash.AppKey);
        req.Content = JsonContent.Create(new { paymentID = paymentId });

        using var res = await _http.CreateClient("gateway").SendAsync(req);
        var body = await res.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        var trxStatus = Str(root, "transactionStatus");
        var trxId = Str(root, "trxId");
        var payer = Str(root, "payerAccount") ?? Str(root, "customerMsisdn") ?? "";

        if (!res.IsSuccessStatusCode || !string.Equals(trxStatus, "Completed", StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(trxId))
            return (false, "failed", Str(root, "statusMessage") ?? "Payment was not completed.");

        // Never trust the gateway response for the amount — settle the order's own due.
        var (ok, error) = await _orders.ConfirmGatewayPaymentAsync(order.Id, PaymentMethod.Bkash, trxId, "bKash gateway", payer);
        if (!ok) return (false, "error", error ?? "Could not record the payment.");

        return (true, "success", "Payment received.");
    }

    private async Task<(bool Paid, string Status, string Message)> CompleteNagadAsync(
        Order order, IQueryCollection query, string? clientIp)
    {
        var referenceId = query["payment_ref_id"].ToString();
        var status = query["status"].ToString();

        if (string.IsNullOrWhiteSpace(referenceId))
            referenceId = order.GatewayPaymentId;
        if (string.IsNullOrWhiteSpace(referenceId))
            return (false, "invalid", "Missing Nagad payment reference.");
        if (!string.Equals(order.GatewayPaymentId, referenceId, StringComparison.Ordinal))
            return (false, "invalid", "Payment does not match this order.");

        if (status is "Aborted" or "Cancelled" or "Failed")
            return (false, status.ToLowerInvariant(), "Payment was not completed.");

        var nagad = _settings.Nagad;
        var verifyUrl = $"{nagad.BaseUrl.TrimEnd('/')}/api/dfs/verify/payment/{Uri.EscapeDataString(referenceId)}";
        using var req = new HttpRequestMessage(HttpMethod.Get, verifyUrl);
        NagadHeaders(req, nagad, clientIp);

        using var res = await _http.CreateClient("gateway").SendAsync(req);
        var body = await res.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        var verifyStatus = Str(root, "status");
        if (!res.IsSuccessStatusCode || !string.Equals(verifyStatus, "Success", StringComparison.OrdinalIgnoreCase))
            return (false, "failed", "Nagad did not confirm the payment.");

        var amountText = Str(root, "amount");
        if (decimal.TryParse(amountText, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) &&
            amount + 0.5m < order.DueAmount)
            return (false, "failed", "Paid amount is less than the order total.");

        var trxId = Str(root, "issuerPaymentRefNo") ?? referenceId;
        var payer = Str(root, "clientMobileNo") ?? "";

        var (ok, error) = await _orders.ConfirmGatewayPaymentAsync(order.Id, PaymentMethod.Nagad, trxId, "Nagad gateway", payer);
        if (!ok) return (false, "error", error ?? "Could not record the payment.");

        return (true, "success", "Payment received.");
    }

    /// <summary>Marks a simulated payment (local demo gateway) as paid.</summary>
    public async Task<(bool Ok, string? Error)> CompleteSimulationAsync(Order order, bool approve)
    {
        if (!Simulation) return (false, "Simulation is disabled.");
        if (!approve) return (false, "cancelled");

        var trxId = $"SIM{DateTime.UtcNow:yyMMddHHmmss}{Random.Shared.Next(100, 999)}";
        return await _orders.ConfirmGatewayPaymentAsync(
            order.Id, order.RequestedPaymentMethod, trxId, "Simulated gateway");
    }

    private string CallbackBase()
    {
        // Prefer the configured public origin (needed behind reverse proxies / tunnels).
        if (!string.IsNullOrWhiteSpace(_settings.PublicBaseUrl))
            return _settings.PublicBaseUrl.TrimEnd('/');
        return "http://localhost:5000";
    }

    private static void NagadHeaders(HttpRequestMessage req, NagadGatewaySettings nagad, string? clientIp)
    {
        req.Headers.TryAddWithoutValidation("X-KM-Api-Version", nagad.ApiVersion);
        req.Headers.TryAddWithoutValidation("X-KM-Client-Type", "PC_WEB");
        req.Headers.TryAddWithoutValidation("X-KM-IP-V4", string.IsNullOrWhiteSpace(clientIp) ? "103.100.200.100" : clientIp);
    }

    private static DateTime BangladeshNow()
    {
        try
        {
            var tz = TimeZoneInfo.FindSystemTimeZoneById("Bangladesh Standard Time");
            return TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz);
        }
        catch
        {
            return DateTime.UtcNow.AddHours(6);
        }
    }

    private static string? Str(JsonElement el, string name) =>
        el.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
}

/// <summary>Keeps one bKash id_token for the whole app (grant calls are rate limited).</summary>
public class BkashTokenCache
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private string _token = "";
    private DateTime _expiresAtUtc = DateTime.MinValue;

    public async Task<string?> GetTokenAsync(IHttpClientFactory http, BkashGatewaySettings settings, ILogger logger)
    {
        if (!string.IsNullOrWhiteSpace(_token) && DateTime.UtcNow < _expiresAtUtc)
            return _token;

        await _lock.WaitAsync();
        try
        {
            if (!string.IsNullOrWhiteSpace(_token) && DateTime.UtcNow < _expiresAtUtc)
                return _token;

            using var req = new HttpRequestMessage(HttpMethod.Post, settings.BaseUrl.TrimEnd('/') + settings.TokenPath);
            req.Headers.TryAddWithoutValidation("username", settings.Username);
            req.Headers.TryAddWithoutValidation("password", settings.Password);
            req.Content = JsonContent.Create(new { app_key = settings.AppKey, app_secret = settings.AppSecret });

            using var res = await http.CreateClient("gateway").SendAsync(req);
            var body = await res.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;

            var token = root.TryGetProperty("id_token", out var t) ? t.GetString() : null;
            var expiresIn = root.TryGetProperty("expires_in", out var e) && e.TryGetInt32(out var seconds) ? seconds : 3600;

            if (string.IsNullOrWhiteSpace(token))
            {
                logger.LogWarning("bKash token grant failed: {Body}", body);
                return null;
            }

            _token = token;
            _expiresAtUtc = DateTime.UtcNow.AddSeconds(Math.Max(60, expiresIn - 120));
            return _token;
        }
        finally
        {
            _lock.Release();
        }
    }
}

/// <summary>RSA key loading (PEM or base64 DER) shared by the Nagad flow.</summary>
internal static class RsaKeys
{
    public static RSA Private(string material)
    {
        var rsa = RSA.Create();
        var text = material.Trim();
        if (text.Contains("BEGIN", StringComparison.OrdinalIgnoreCase))
        {
            rsa.ImportFromPem(text);
            return rsa;
        }

        var bytes = Convert.FromBase64String(StripWhitespace(text));
        try { rsa.ImportPkcs8PrivateKey(bytes, out _); }
        catch (CryptographicException) { rsa.ImportRSAPrivateKey(bytes, out _); }
        return rsa;
    }

    public static RSA Public(string material)
    {
        var rsa = RSA.Create();
        var text = material.Trim();
        if (text.Contains("BEGIN", StringComparison.OrdinalIgnoreCase))
        {
            rsa.ImportFromPem(text);
            return rsa;
        }

        var bytes = Convert.FromBase64String(StripWhitespace(text));
        try { rsa.ImportSubjectPublicKeyInfo(bytes, out _); }
        catch (CryptographicException) { rsa.ImportRSAPublicKey(bytes, out _); }
        return rsa;
    }

    private static string StripWhitespace(string value) =>
        new(value.Where(c => !char.IsWhiteSpace(c)).ToArray());
}
