using Isdlc.Application.QuestionBank;
using Isdlc.Domain.QuestionBank;
using Isdlc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Isdlc.Infrastructure.QuestionBank;

/// <summary>
/// The three set types, empty, from Seed/question-sets: what a set is (name, answer mode, shared options with their meanings,
/// bands) comes from the file; its questions do not (Faz 8 · B6-1). The copies are the company's own (no TemplateCode), so
/// the startup sync never touches them.
/// </summary>
public class QuestionSetDefaults(IsdlcDbContext db) : IQuestionSetDefaults
{
    public async Task<int> AddMissingAsync(CancellationToken cancellationToken)
    {
        var existing = await db.QuestionSets.Select(s => s.Code).ToListAsync(cancellationToken);
        var added = 0;

        foreach (var file in QuestionSetFile.ReadAll().Where(f => !existing.Contains(f.Code)))
        {
            db.QuestionSets.Add(new QuestionSet
            {
                Code = file.Code,
                Name = file.Name,
                SourceDocument = file.SourceDocument,
                Version = file.Version,
                Bands = file.BandsJson(),
                Options = file.Options
                    .Select((o, i) => new QuestionOption
                    {
                        Key = file.SharedOptionKey(o),
                        Label = o.Label,
                        Meaning = o.Meaning,
                        IsScored = o.IsScored,
                        RequiresNote = o.RequiresNote,
                        Order = i + 1,
                    })
                    .ToList(),
            });
            added++;
        }

        return added;
    }
}
