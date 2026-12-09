using Isdlc.Application.Chat;
using Isdlc.Domain.Chat;

namespace Isdlc.Application.Tests.Chat;

public class ChatRulesTests
{
    [Fact]
    public void DirectKey_EitherOrder_IsTheSame()
    {
        Assert.Equal("3:12", ChatRules.DirectKey(12, 3));
        Assert.Equal(ChatRules.DirectKey(12, 3), ChatRules.DirectKey(3, 12));
    }

    [Theory]
    [InlineData("@asistan bu hafta ne bitiyor?")]
    [InlineData("Peki @Asistan, riskler?")]
    [InlineData("@ASİSTAN özetle")]
    [InlineData("@ASISTAN özetle")]
    [InlineData("soru şu:@asistan.")]
    public void MentionsAssistant_Mentioned_True(string text) => Assert.True(ChatRules.MentionsAssistant(text));

    [Theory]
    [InlineData("asistan bu hafta ne bitiyor?")]
    [InlineData("@asistanlar toplansın")]
    [InlineData("e@asistan.com")]
    [InlineData("")]
    [InlineData(null)]
    public void MentionsAssistant_NotMentioned_False(string? text) => Assert.False(ChatRules.MentionsAssistant(text));

    [Fact]
    public void TitleFrom_LongFirstLine_IsCut()
    {
        var title = ChatRules.TitleFrom(new string('a', 200) + "\nikinci satır");

        Assert.Equal(80, title.Length);
        Assert.EndsWith("…", title);
    }

    [Fact]
    public void TitleFrom_UsesOnlyTheFirstLine() =>
        Assert.Equal("Proje ne durumda?", ChatRules.TitleFrom("  Proje ne durumda?\nAyrıntı"));

    [Fact]
    public void WithSources_NamesEachDocumentOnce() =>
        Assert.Equal("Cevap.\n\nKaynak: İzin, Masraf", ChatRules.WithSources(" Cevap. ", ["İzin", "Masraf", "İzin"]));

    [Fact]
    public void WithSources_NoDocument_AnswerOnly() => Assert.Equal("Cevap.", ChatRules.WithSources("Cevap.", []));

    [Fact]
    public void WithSources_TooLong_IsCutToTheColumn() =>
        Assert.Equal(ChatMessage.MaxStoredTextLength, ChatRules.WithSources(new string('a', 9000), ["Belge"]).Length);
}
