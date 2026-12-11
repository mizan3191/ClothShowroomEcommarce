namespace ClothShowroom.Common;

/// <summary>
/// Configuration for the read-only admin analytics assistant ("Clothique AI Analyst").
/// The API key must come from user-secrets, environment variables or the host's
/// secret store — never from a file that is committed to source control.
/// </summary>
public class AiSettings
{
    /// <summary>Master switch. When false the AI page is hidden and the service refuses to answer.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Gemini, OpenAI or None. "None" keeps the deterministic offline answers only.</summary>
    public string Provider { get; set; } = "Gemini";

    /// <summary>
    /// Optional custom endpoint. Gemini defaults to https://generativelanguage.googleapis.com/v1beta,
    /// OpenAI-compatible providers default to https://api.openai.com/v1.
    /// </summary>
    public string BaseUrl { get; set; } = "";

    public string ApiKey { get; set; } = "";
    public string Model { get; set; } = "gemini-2.0-flash";
    public int MaxOutputTokens { get; set; } = 1200;
    public int TimeoutSeconds { get; set; } = 30;

    /// <summary>Hard cap on rows returned by any analytics tool.</summary>
    public int MaxRows { get; set; } = 200;

    /// <summary>Simple per-user throttle to keep one account from draining the API quota.</summary>
    public int MaxQuestionsPerHour { get; set; } = 60;

    public bool HasProvider =>
        Enabled
        && !string.IsNullOrWhiteSpace(ApiKey)
        && !string.IsNullOrWhiteSpace(Model)
        && !string.Equals(Provider, "None", StringComparison.OrdinalIgnoreCase)
        && !string.Equals(Provider, "Off", StringComparison.OrdinalIgnoreCase);
}

/// <summary>A small, already-aggregated table that the admin UI can render directly.</summary>
public class AiTable
{
    public string Title { get; set; } = "";
    public List<string> Columns { get; set; } = new();
    public List<List<string>> Rows { get; set; } = new();
    public string Footer { get; set; } = "";
}

/// <summary>Result of one approved read-only analytics tool.</summary>
public class AiToolResult
{
    public string Tool { get; set; } = "";
    public string RangeLabel { get; set; } = "";
    public string Headline { get; set; } = "";
    public AiTable? Table { get; set; }

    /// <summary>
    /// Compact aggregate-only JSON that may be sent to the AI provider.
    /// It must never contain customer names, phones, emails, addresses or secrets.
    /// </summary>
    public string DataJson { get; set; } = "{}";

    public int RowCount { get; set; }
}

/// <summary>One answer rendered in the admin chat.</summary>
public class AiAnswer
{
    public bool Ok { get; set; } = true;
    public string Answer { get; set; } = "";
    public string RangeLabel { get; set; } = "";
    public string Tool { get; set; } = "";
    public AiTable? Table { get; set; }
    public bool AiGenerated { get; set; }

    /// <summary>Extra context for the UI, e.g. "offline mode" or "policy denial".</summary>
    public string Note { get; set; } = "";

    public string? Error { get; set; }
    public int RowCount { get; set; }
    public long ElapsedMs { get; set; }
}

/// <summary>One question/answer pair kept in the page's chat history.</summary>
public class AiTurn
{
    public string Question { get; set; } = "";
    public AiAnswer? Answer { get; set; }
    public DateTime AskedAtLocal { get; set; } = DateTime.Now;
}

/// <summary>Bangla display helpers shared by the AI manager, service and page.</summary>
public static class AiText
{
    private static readonly char[] BnDigits = { '০', '১', '২', '৩', '৪', '৫', '৬', '৭', '৮', '৯' };

    private static readonly string[] BnMonths =
    {
        "জানুয়ারি", "ফেব্রুয়ারি", "মার্চ", "এপ্রিল", "মে", "জুন",
        "জুলাই", "আগস্ট", "সেপ্টেম্বর", "অক্টোবর", "নভেম্বর", "ডিসেম্বর"
    };

    public static string Bn(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        var chars = value.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (chars[i] is >= '0' and <= '9') chars[i] = BnDigits[chars[i] - '0'];
        }
        return new string(chars);
    }

    public static string Money(decimal amount) => "৳" + Bn(amount.ToString("N0", System.Globalization.CultureInfo.InvariantCulture));

    public static string Number(decimal amount) => Bn(amount.ToString("N0", System.Globalization.CultureInfo.InvariantCulture));

    public static string Percent(double value) => Bn(value.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)) + "%";

    public static string Date(DateTime localDate) =>
        Bn(localDate.Day.ToString()) + " " + BnMonths[Math.Clamp(localDate.Month - 1, 0, 11)] + " " + Bn(localDate.Year.ToString());

    public static string Range(DateTime fromLocal, DateTime toLocalInclusive) =>
        fromLocal.Date == toLocalInclusive.Date
            ? Date(fromLocal)
            : Date(fromLocal) + " – " + Date(toLocalInclusive);
}
