using System.Text.Json;
using System.Text.Json.Serialization;
using Isdlc.Domain.Agents;
using Isdlc.Domain.Automations;
using Isdlc.Domain.Projects;

namespace Isdlc.Application.Automations;

/// <summary>Rules every automation shares (docs/automations.md); pure, tested without a database.</summary>
public static class AutomationRules
{
    /// <summary>Calls made for one run before it is Failed ("Tekrar dene" starts again).</summary>
    public const int MaxAttempts = 3;

    /// <summary>Only records created this recently start a run, so switching an automation on does not process old ones.</summary>
    public static readonly TimeSpan NewRecordWindow = TimeSpan.FromDays(1);

    public const string FailedMessage = "Otomasyon çalıştırılamadı.";
    public const string NotFoundMessage = "Asistanın önerisi bulunamadı.";
    public const string RetryOnlyFailedMessage = "Yalnızca çalıştırılamayan bir otomasyon yeniden denenebilir.";

    /// <summary>The result as stored: enums as names, camelCase.</summary>
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public static string Write<T>(T result) => JsonSerializer.Serialize(result, Json);

    public static T? Read<T>(string? json) where T : class =>
        string.IsNullOrEmpty(json) ? null : JsonSerializer.Deserialize<T>(json, Json);

    /// <summary>A failed run may start again while its record still waits for it.</summary>
    public static bool CanRetry(AutomationKind kind, ProjectStatus projectStatus) => kind switch
    {
        AutomationKind.RequestTriage => projectStatus == ProjectStatus.UnderReview,
        _ => Projects.ProjectStatusRules.TakesRecords(projectStatus),
    };

    public static string Cut(string? text, int length)
    {
        var value = text?.Trim() ?? string.Empty;
        return value.Length <= length ? value : string.Concat(value.AsSpan(0, length - 1), "…");
    }

    public static AutomationDefinition Definition(AutomationKind kind) => Catalog.Single(d => d.Kind == kind);

    /// <summary>
    /// What the menu says about each automation. Like a Volobox playbook's "Sınırlar", every one says what it never does.
    /// </summary>
    public static readonly IReadOnlyList<AutomationDefinition> Catalog =
    [
        new(
            AutomationKind.RequestTriage,
            AiAssistant.RequestTriage,
            "Talep ön değerlendirmesi",
            "Yeni açılan talebi okur ve karar verecek kişinin önüne hazırlar.",
            "Talep açıldığında (Değerlendirmede)",
            [
                "Talebin türü boş ya da açıkça yanlışsa doğrusunu önerir.",
                "Karar için tek bir bilgi eksikse talebi açan kişiye sorar.",
                "Şirketin açık taleplerinden biri aynı işi istiyorsa onu gösterir.",
                "Söylenecek bir şey varsa talebi açan kişiye ve atananlara bildirim gönderir.",
            ],
            [
                "Talebi onaylamaz, reddetmez, ertelemez, önceliklendirmez.",
                "Talepte hiçbir şeyi kendisi değiştirmez; tür önerisini bir kişi uygular.",
                "Talepleri kapatmaz ya da birleştirmez.",
            ]),
        new(
            AutomationKind.MeetingActions,
            AiAssistant.MeetingActions,
            "Tutanaktan karar ve aksiyon önerisi",
            "Kararları ve aksiyonları açık konuya aktarılmadan kaydedilen tutanağı okur, bunları önerir.",
            "Tutanak kaydedildiğinde (açık konusu yoksa)",
            [
                "Tutanağın gündem, özet ve sonraki adımlarından kararları, aksiyonları ve soruları çıkarır.",
                "Aksiyonun sorumlusunu ekipten ya da katılımcılardan bulmaya çalışır.",
                "Önerileri tutanakta gösterir ve tutanağı yazan kişiye bildirim gönderir.",
            ],
            [
                "Açık konuyu kendisi oluşturmaz; her öneriyi bir kişi \"Ekle\" ile kaydeder.",
                "Tutanağı değiştirmez.",
                "Açık konusu olan tutanakta çalışmaz.",
            ]),
    ];
}

/// <summary>One automation in the catalog. Assistant is the one its calls are counted under in AiUsage.</summary>
public record AutomationDefinition(
    AutomationKind Kind,
    AiAssistant Assistant,
    string Name,
    string Description,
    string Trigger,
    IReadOnlyList<string> Does,
    IReadOnlyList<string> Never);
