using System.Text;
using Isdlc.Application.Agents;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.WorkItems;

namespace Isdlc.Application.Tests.WorkItems;

/// <summary>Reading an .eddx diagram and turning a page into a template draft; no database.</summary>
public class EddxTemplateRulesTests
{
    private static EddxFlow.Page ReadOne(EddxSamples.Page page) =>
        EddxFlow.Read(new MemoryStream(EddxSamples.Build(page))).Single();

    [Fact]
    public void Read_Page_GivesTextBoxesDecisionsAndGluedArrows()
    {
        var page = ReadOne(EddxSamples.ItSupport());

        Assert.Equal(1, page.Number);
        Assert.Equal("11 - IT DESTEK", page.Name);
        Assert.Equal(9, page.Boxes.Count);
        Assert.Equal(EddxFlow.BoxKind.Decision, page.Boxes.Single(b => b.Id == "104").Kind);
        Assert.Contains(page.Arrows, a => a is { FromId: "104", ToId: "105", Label: "Hayır" });
    }

    [Fact]
    public void Read_NotAZip_IsRefused()
    {
        var error = Assert.Throws<BusinessRuleException>(() => EddxFlow.Read(new MemoryStream(Encoding.UTF8.GetBytes("düz metin"))));
        Assert.Equal(EddxFlow.UnreadableMessage, error.Message);
    }

    [Fact]
    public void Read_ZipWithoutPages_IsRefused()
    {
        using var output = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(output, System.IO.Compression.ZipArchiveMode.Create, true))
        {
            zip.CreateEntry("document.xml");
        }

        var error = Assert.Throws<BusinessRuleException>(() => EddxFlow.Read(new MemoryStream(output.ToArray())));
        Assert.Equal(EddxFlow.NoPagesMessage, error.Message);
    }

    [Fact]
    public void ToDraft_ItSupport_StepsInFlowOrderWithoutStartEndAndTitle()
    {
        var (draft, steps) = EddxTemplateRules.ToDraft(ReadOne(EddxSamples.ItSupport()), "ISDLC.eddx");

        Assert.Equal("IT DESTEK", draft.Name);
        Assert.Equal(
            ["Kullanıcı sorun bildirir", "İlk inceleme ve teşhis", "Çözüm bulundu mu?", "Detaylı inceleme yapılır",
                "Kullanıcı onayı alınır", "Sorun giderildi"],
            draft.WorkItems.Select(w => w.Title));
        Assert.Equal(["w1", "w2", "w3", "w4", "w5", "w6"], steps.Select(s => s.Key));
        Assert.True(steps.Single(s => s.Title == "Çözüm bulundu mu?").IsDecision);
        Assert.Contains(draft.Warnings, w => w.StartsWith("Oklarla bağlı olmayan 1 kutu", StringComparison.Ordinal));
    }

    [Fact]
    public void ToDraft_ArrowsBecomeWaitingLinks_BothBranchesFeedTheJoin()
    {
        var (draft, _) = EddxTemplateRules.ToDraft(ReadOne(EddxSamples.ItSupport()), "ISDLC.eddx");
        string Key(string title) => draft.WorkItems.Single(w => w.Title == title).Key;

        var links = draft.Links.Select(l => (l.WorkItemKey, l.WaitsForKey)).ToHashSet();
        Assert.Contains((Key("İlk inceleme ve teşhis"), Key("Kullanıcı sorun bildirir")), links);
        Assert.Contains((Key("Sorun giderildi"), Key("Çözüm bulundu mu?")), links);
        Assert.Contains((Key("Sorun giderildi"), Key("Kullanıcı onayı alınır")), links);
        Assert.Equal(6, links.Count);
    }

    [Fact]
    public void ToDraft_Decision_KeepsItsBranchesInTheDescription()
    {
        var (draft, _) = EddxTemplateRules.ToDraft(ReadOne(EddxSamples.ItSupport()), "ISDLC.eddx");

        var decision = draft.WorkItems.Single(w => w.Title == "Çözüm bulundu mu?");
        Assert.Equal("Karar adımı. Evet → Sorun giderildi; Hayır → Detaylı inceleme yapılır.", decision.Description);
        Assert.Contains(draft.Warnings, w => w.StartsWith("1 karar adımı", StringComparison.Ordinal));
    }

    [Fact]
    public void ToDraft_ApprovalInTheText_IsMarked()
    {
        var (draft, _) = EddxTemplateRules.ToDraft(ReadOne(EddxSamples.ItSupport()), "ISDLC.eddx");

        Assert.Equal(["Kullanıcı onayı alınır"], draft.WorkItems.Where(w => w.RequiresApproval).Select(w => w.Title));
    }

    [Fact]
    public void ToDraft_LoopBack_IsNotALinkAndIsWarned()
    {
        var page = new EddxSamples.Page(
            "Döngü",
            [new("1", "Taslak hazırlanır", 0), new("2", "Taslak incelenir", 10), new("3", "Uygun mu?", 20, "Diamond"),
                new("4", "Yayınlanır", 30)],
            [new("1", "2"), new("2", "3"), new("3", "1", "Hayır"), new("3", "4", "Evet")]);

        var (draft, _) = EddxTemplateRules.ToDraft(ReadOne(page), "x.eddx");

        Assert.Equal(["Taslak hazırlanır", "Taslak incelenir", "Uygun mu?", "Yayınlanır"], draft.WorkItems.Select(w => w.Title));
        Assert.Equal(3, draft.Links.Count);
        Assert.Contains(draft.Warnings, w => w.StartsWith("1 geri dönüş oku", StringComparison.Ordinal));

        // The draft passes the same checks as the AI's drafts: nothing more is dropped.
        var (content, warnings) = TemplateDraftRules.Clean(draft);
        Assert.Equal(3, content.Links.Count);
        Assert.DoesNotContain(warnings, w => w.Contains("geçersiz", StringComparison.Ordinal));
    }

    [Fact]
    public void ToDraft_PageWithoutArrows_IsRefused()
    {
        var page = new EddxSamples.Page("Kapak", [new("1", "Doküman Kategorisi", 0), new("2", "ISDLC", 10)], []);

        var error = Assert.Throws<BusinessRuleException>(() => EddxTemplateRules.ToDraft(ReadOne(page), "x.eddx"));
        Assert.Equal(EddxTemplateRules.NoFlowMessage, error.Message);
    }

    [Theory]
    [InlineData("4 - TEKLİF", "TEKLİF")]
    [InlineData("13- HESAP VE ŞİFRE YÖNETİMİ", "HESAP VE ŞİFRE YÖNETİMİ")]
    [InlineData("Akışlar", "Akışlar")]
    [InlineData("2024", "2024")]
    public void TemplateName_DropsTheLeadingNumber(string page, string expected) =>
        Assert.Equal(expected, EddxTemplateRules.TemplateName(page));

    [Theory]
    [InlineData("Başla", true)]
    [InlineData("BAŞLA", true)]
    [InlineData("Süreç Tamamlandı.", true)]
    [InlineData("Başlangıç toplantısı yapılır", false)]
    public void IsTerminal_OnlyStartAndEndMarks(string text, bool expected) =>
        Assert.Equal(expected, EddxTemplateRules.IsTerminal(text));
}
