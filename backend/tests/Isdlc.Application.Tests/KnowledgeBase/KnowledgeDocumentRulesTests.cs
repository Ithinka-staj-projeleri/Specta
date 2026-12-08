using Isdlc.Application.Agents;
using Isdlc.Application.KnowledgeBase;
using Isdlc.Domain.KnowledgeBase;

namespace Isdlc.Application.Tests.KnowledgeBase;

/// <summary>Which files the Bilgi Bankası accepts, their title and where they are kept (docs/knowledge-base.md → Kurallar).</summary>
public class KnowledgeDocumentRulesTests
{
    [Theory]
    [InlineData("izin.txt")]
    [InlineData("Süreç.MD")]
    [InlineData("el kitabı.docx")]
    public void WhyRejected_TextMarkdownOrWord_IsAccepted(string fileName)
    {
        Assert.Null(KnowledgeDocumentRules.WhyRejected(fileName, 100));
    }

    [Theory]
    [InlineData("kapsam.pdf")]
    [InlineData("tablo.xlsx")]
    [InlineData("eski.doc")]
    [InlineData("makro.docm")]
    [InlineData("uzantisiz")]
    public void WhyRejected_OtherType_SaysWhichAreRead(string fileName)
    {
        Assert.Equal(DocumentText.UnsupportedMessage, KnowledgeDocumentRules.WhyRejected(fileName, 100));
    }

    [Fact]
    public void WhyRejected_Empty_IsRefused()
    {
        Assert.Equal(KnowledgeDocumentRules.EmptyMessage, KnowledgeDocumentRules.WhyRejected("a.txt", 0));
    }

    [Fact]
    public void WhyRejected_OverTenMegabytes_IsRefused()
    {
        Assert.Null(KnowledgeDocumentRules.WhyRejected("a.txt", KnowledgeDocumentRules.MaxBytes));
        Assert.Equal(
            KnowledgeDocumentRules.TooLargeMessage, KnowledgeDocumentRules.WhyRejected("a.txt", KnowledgeDocumentRules.MaxBytes + 1));
    }

    [Fact]
    public void WhyRejected_NameTooLong_IsRefused()
    {
        var name = new string('a', 252) + ".txt";

        Assert.Equal(KnowledgeDocumentRules.FileNameTooLongMessage, KnowledgeDocumentRules.WhyRejected(name, 1));
    }

    [Theory]
    [InlineData(null, "İzin Yönetmeliği.docx", "İzin Yönetmeliği")]
    [InlineData("  ", "notlar.md", "notlar")]
    [InlineData("  El Kitabı  ", "x.txt", "El Kitabı")]
    [InlineData(null, ".md", ".md")]
    public void TitleOf_TypedTitleOrFileNameWithoutExtension(string? title, string fileName, string expected)
    {
        Assert.Equal(expected, KnowledgeDocumentRules.TitleOf(title, fileName));
    }

    [Fact]
    public void TitleOf_TooLong_IsCut()
    {
        Assert.Equal(KnowledgeDocument.MaxTitleLength, KnowledgeDocumentRules.TitleOf(new string('a', 300), "x.txt").Length);
    }

    [Fact]
    public void StorageKey_KeepsOnlyTheExtensionOfTheUsersName()
    {
        var id = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");

        Assert.Equal("7/knowledge/0f8fad5bd9cb469fa16570867728950e.docx",
            KnowledgeDocumentRules.StorageKey(7, "../../El Kitabı.DOCX", id));
    }

    [Fact]
    public void StorageKey_UnsupportedExtension_Throws()
    {
        Assert.Throws<ArgumentException>(() => KnowledgeDocumentRules.StorageKey(7, "a.pdf", Guid.NewGuid()));
    }

    [Fact]
    public void Cut_LongerThanTheLimit_KeepsTheBeginning()
    {
        var (text, truncated) = KnowledgeDocumentRules.Cut(new string('a', KnowledgeDocumentRules.MaxText + 1));

        Assert.True(truncated);
        Assert.Equal(KnowledgeDocumentRules.MaxText, text.Length);
        Assert.Equal(("kısa", false), KnowledgeDocumentRules.Cut("kısa"));
    }
}
