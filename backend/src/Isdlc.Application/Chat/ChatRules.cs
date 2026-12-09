using System.Globalization;
using System.Text.RegularExpressions;
using Isdlc.Domain.Chat;

namespace Isdlc.Application.Chat;

/// <summary>Pure rules of Mesajlar (docs/chat.md), tested without a database.</summary>
public static partial class ChatRules
{
    public const string NotFoundMessage = "Konuşma bulunamadı.";

    public const string SelfMessage = "Kendinizle konuşma açamazsınız.";

    public const string NotProjectMemberMessage = "Proje grubunu yalnızca projede çalışanlar açabilir.";

    public const string InactivePersonMessage = "Bu kişi artık aktif değil; mesaj gönderilemez.";

    public const string AssistantNotInDirectMessage = "Asistan özel konuşmalara katılmaz.";

    public const string NothingToAnswerMessage = "Asistanın cevaplayacağı bir mesaj yok.";

    public const string AssistantNotAvailableMessage = "Yapay zekâ asistanı bu ortamda açık değil.";

    public const string NewAssistantTitle = "Yeni konuşma";

    /// <summary>Messages a page holds, and messages the assistant reads.</summary>
    public const int PageSize = 50;

    public const int AssistantHistory = 20;

    private const int TitleLength = 80;

    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    /// <summary>The key that keeps two people to one direct conversation, whichever of them opens it.</summary>
    public static string DirectKey(int userId, int otherUserId) =>
        string.Create(CultureInfo.InvariantCulture, $"{Math.Min(userId, otherUserId)}:{Math.Max(userId, otherUserId)}");

    /// <summary>"@asistan" anywhere as a word, in any case ("@Asistan", "@ASİSTAN").</summary>
    public static bool MentionsAssistant(string? text) =>
        text is not null && MentionPattern().IsMatch(text.ToLower(Turkish));

    /// <summary>An assistant conversation's title: the first line of its first message, cut.</summary>
    public static string TitleFrom(string text)
    {
        var line = text.Trim().Split('\n', 2)[0].Trim();
        if (line.Length == 0)
        {
            return NewAssistantTitle;
        }

        return line.Length > TitleLength ? line[..(TitleLength - 1)].TrimEnd() + "…" : line;
    }

    /// <summary>The assistant's answer with the documents it used named at the end, cut to the column.</summary>
    public static string WithSources(string answer, IReadOnlyCollection<string> documentTitles)
    {
        var text = answer.Trim();
        if (documentTitles.Count > 0)
        {
            text += "\n\nKaynak: " + string.Join(", ", documentTitles.Distinct());
        }

        return text.Length > ChatMessage.MaxStoredTextLength ? text[..ChatMessage.MaxStoredTextLength] : text;
    }


    // Lowered the Turkish way first, so "@ASİSTAN" is "@asistan" and "@ASISTAN" is "@asıstan".
    [GeneratedRegex(@"(?<![\p{L}\p{N}_])@as[iı]stan(?![\p{L}\p{N}_])")]
    private static partial Regex MentionPattern();
}
