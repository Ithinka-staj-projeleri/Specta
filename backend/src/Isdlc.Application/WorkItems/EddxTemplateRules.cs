using System.Globalization;
using Isdlc.Application.Agents;

namespace Isdlc.Application.WorkItems;

/// <summary>
/// Turns one page of an .eddx diagram into a project template draft, without a model: every connected box is a work
/// item in the flow's order, every arrow a waiting link (the item at the arrow's head waits for the one at its tail).
/// Start and end boxes ("Başla", "Süreç Tamamlandı") are left out and the items around them linked directly. A decision
/// keeps its branches in its description, since a template has no branching. Arrows that lead back to an earlier step
/// (a loop) cannot be links and are left out. Pure: tested without a database.
/// Contract: docs/work-items.md → "Akış şemasından şablon (.eddx)".
/// </summary>
public static class EddxTemplateRules
{
    public const string NoFlowMessage = "Bu sayfada oklarla bağlı adım yok; başka bir sayfa seçin.";

    /// <summary>The page's own name keeps its number ("4 - TEKLİF"); the template's name drops it.</summary>
    private static readonly char[] NumberMarks = ['-', '.', ')', ' '];

    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    /// <summary>Boxes that only mark where the flow starts or ends; lowercase, Turkish.</summary>
    private static readonly HashSet<string> Terminals =
    [
        "başla", "başlat", "başlangıç", "start", "bitir", "bitiş", "son", "end", "süreç tamamlandı", "süreç sonu",
        "süreç biter", "süreç bitti", "akış sonu",
    ];

    /// <summary>One work item of the draft as the AI grouping sees it: its key, title and whether it is a decision.</summary>
    public sealed record Step(string Key, string Title, bool IsDecision);

    public sealed record Result(TemplateAgentDraft Draft, IReadOnlyList<Step> Steps);

    public static Result ToDraft(EddxFlow.Page page, string fileName)
    {
        var boxes = page.Boxes.GroupBy(b => b.Id).ToDictionary(g => g.Key, g => g.First());

        // Only arrows between two boxes with text; the same arrow drawn twice counts once.
        var arrows = page.Arrows
            .Where(a => a.FromId != a.ToId && boxes.ContainsKey(a.FromId) && boxes.ContainsKey(a.ToId))
            .GroupBy(a => (a.FromId, a.ToId))
            .Select(g => g.First())
            .ToList();
        if (arrows.Count == 0)
        {
            throw new Common.Exceptions.BusinessRuleException(NoFlowMessage);
        }

        var connected = arrows.SelectMany(a => new[] { a.FromId, a.ToId }).ToHashSet();
        var warnings = new List<string>();
        var unconnected = boxes.Keys.Count(id => !connected.Contains(id));
        if (unconnected > 0)
        {
            warnings.Add($"Oklarla bağlı olmayan {unconnected} kutu alınmadı (başlık, not, açıklama gibi).");
        }

        // Start and end boxes go; whatever led into them is linked to whatever came out of them.
        var terminals = connected.Where(id => IsTerminal(boxes[id].Text)).ToHashSet();
        var edges = Bridge(arrows.Select(a => (a.FromId, a.ToId)).ToList(), terminals);
        var steps = connected.Where(id => !terminals.Contains(id)).ToList();
        if (steps.Count == 0)
        {
            throw new Common.Exceptions.BusinessRuleException(NoFlowMessage);
        }

        var (order, loops) = Order(steps, edges, id => (boxes[id].Y, boxes[id].X));
        if (loops > 0)
        {
            warnings.Add($"{loops} geri dönüş oku (döngü) bekleme bağlantısına çevrilmedi; şablonda bir görev ancak "
                + "kendinden önceki görevleri bekleyebilir. Bu adımlar projede gerekirse yeniden açılır.");
        }

        var keys = order.Select((id, i) => (id, Key: $"w{i + 1}")).ToDictionary(x => x.id, x => x.Key);
        var position = order.Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i);
        var decisions = 0;
        var items = new List<TemplateAgentWorkItem>();
        var resultSteps = new List<Step>();
        foreach (var id in order)
        {
            var box = boxes[id];
            var isDecision = box.Kind == EddxFlow.BoxKind.Decision;
            var title = TemplateDraftRules.Cut(box.Text, TemplateDraftRules.MaxTitle)!;
            var description = Describe(box, title, arrows.Where(a => a.FromId == id).ToList(), boxes, terminals);
            if (isDecision)
            {
                decisions++;
            }

            items.Add(new TemplateAgentWorkItem(keys[id], null, title, description, "None", MentionsApproval(box.Text)));
            resultSteps.Add(new Step(keys[id], title, isDecision));
        }

        // Only forward arrows: a backward one closes a loop.
        var links = edges
            .Where(e => keys.ContainsKey(e.From) && keys.ContainsKey(e.To) && position[e.From] < position[e.To])
            .Select(e => new TemplateAgentLink(keys[e.To], keys[e.From]))
            .Distinct()
            .ToList();

        if (decisions > 0)
        {
            warnings.Add($"{decisions} karar adımı görev olarak alındı; dalları açıklamalarında. Şablonda dallanma yok: "
                + "projede kullanılmayan dalın görevleri İptal Edildi yapılır.");
        }

        var name = TemplateDraftRules.Cut(TemplateName(page.Name), TemplateDraftRules.MaxName);
        var source = $"{Path.GetFileName(fileName)} · {page.Name}";
        var draft = new TemplateAgentDraft(
            name,
            TemplateDraftRules.Cut($"Akış şemasından aktarıldı: {source}.", TemplateDraftRules.MaxText),
            [],
            items,
            links,
            warnings,
            string.Empty);
        return new Result(draft, resultSteps);
    }

    /// <summary>The page name without its leading number: "4 - TEKLİF" → "TEKLİF".</summary>
    public static string TemplateName(string pageName)
    {
        var name = pageName.TrimStart();
        var digits = name.TakeWhile(char.IsDigit).Count();
        return digits > 0 && name[digits..].TrimStart(NumberMarks) is { Length: > 0 } rest ? rest : pageName.Trim();
    }

    public static bool IsTerminal(string text) =>
        Terminals.Contains(text.Trim().TrimEnd('.', '!').ToLower(Turkish));

    /// <summary>"Onay", "onaylanır", "onayı alınır" in the step's text: it needs approval unless the model says otherwise.</summary>
    public static bool MentionsApproval(string text) => text.ToLower(Turkish).Contains("onay", StringComparison.Ordinal);

    /// <summary>The full text when the title had to be cut, and a decision's branches.</summary>
    private static string? Describe(
        EddxFlow.Box box, string title, List<EddxFlow.Arrow> outgoing, Dictionary<string, EddxFlow.Box> boxes,
        HashSet<string> terminals)
    {
        var parts = new List<string>();
        if (title.Length < box.Text.Length)
        {
            parts.Add(box.Text);
        }

        if (box.Kind == EddxFlow.BoxKind.Decision && outgoing.Count > 0)
        {
            var branches = outgoing.Select(a =>
            {
                var label = a.Label.Length > 0 ? a.Label : "Dal";
                var target = terminals.Contains(a.ToId) ? "süreç biter" : boxes[a.ToId].Text;
                return $"{label} → {target}";
            });
            parts.Add("Karar adımı. " + string.Join("; ", branches) + ".");
        }

        return TemplateDraftRules.Cut(string.Join("\n\n", parts), TemplateDraftRules.MaxText);
    }

    /// <summary>Removes the given nodes, linking each of their predecessors to each of their successors.</summary>
    private static List<(string From, string To)> Bridge(List<(string From, string To)> edges, HashSet<string> removed)
    {
        var result = edges.ToHashSet();
        foreach (var node in removed)
        {
            var into = result.Where(e => e.To == node).Select(e => e.From).ToList();
            var outOf = result.Where(e => e.From == node).Select(e => e.To).ToList();
            result.RemoveWhere(e => e.From == node || e.To == node);
            foreach (var from in into)
            {
                foreach (var to in outOf.Where(to => to != from))
                {
                    result.Add((from, to));
                }
            }
        }

        return result.ToList();
    }

    /// <summary>
    /// The flow's order: a step comes after every step that leads to it; among the ready ones, the highest on the page
    /// first, then the leftmost. When only loops are left, the highest remaining step starts and the arrows still leading
    /// into it are counted as loops.
    /// </summary>
    private static (List<string> Order, int Loops) Order(
        List<string> nodes, List<(string From, string To)> edges, Func<string, (double, double)> place)
    {
        var incoming = nodes.ToDictionary(n => n, n => edges.Where(e => e.To == n).Select(e => e.From).ToHashSet());
        var done = new HashSet<string>();
        var order = new List<string>();
        var loops = 0;
        while (order.Count < nodes.Count)
        {
            var pending = nodes.Where(n => !done.Contains(n)).OrderBy(place).ToList();
            var next = pending.FirstOrDefault(n => incoming[n].All(done.Contains));
            if (next is null)
            {
                next = pending[0];
                loops += incoming[next].Count(from => !done.Contains(from));
            }

            done.Add(next);
            order.Add(next);
        }

        return (order, loops);
    }
}
