using Isdlc.Domain.QuestionBank;
using Isdlc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Isdlc.Infrastructure.QuestionBank;

/// <summary>
/// Loads Seed/question-sets/*.json into the company in ITenantContext and keeps its copies in line with them
/// (docs/question-bank-api.md → Seed; docs/multi-tenancy.md → Seed ve şablon). Sets are matched by template code; a set the
/// company changed (IsCustomized) is left as it is.
/// sets, questions and options are matched by their permanent keys; texts are updated in place, new ones are added,
/// a question that left the file becomes inactive (never deleted, so its answers stay). Runs on every start; an unchanged
/// database is not written to. Wrong files stop the start-up before anything is written.
/// </summary>
public class QuestionSetSeeder(IsdlcDbContext db, ILogger<QuestionSetSeeder> logger)
{
    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var files = QuestionSetFile.ReadAll();
        var errors = QuestionSetFileValidator.Validate(files);
        if (errors.Count > 0)
        {
            throw new InvalidOperationException(
                "Question set files are not valid:" + Environment.NewLine + string.Join(Environment.NewLine, errors));
        }

        var all = await db.QuestionSets
            .Include(s => s.Options)
            .Include(s => s.Questions)
            .ToListAsync(cancellationToken);
        var sets = all.Where(s => s.TemplateCode is not null).ToDictionary(s => s.TemplateCode!);

        var changes = 0;
        foreach (var file in files)
        {
            if (!sets.TryGetValue(file.Code, out var set))
            {
                if (all.Any(s => s.Code == file.Code))
                {
                    // The company made a set of its own with the template's code; its own set wins.
                    logger.LogWarning("Question set template {Code} is not copied: the company has its own set with that code.", file.Code);
                    continue;
                }

                set = new QuestionSet { Code = file.Code, TemplateCode = file.Code };
                db.QuestionSets.Add(set);
                changes++;
            }
            else if (set.IsCustomized)
            {
                continue;
            }

            changes += SyncSet(set, file);
        }

        if (changes > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Question bank: {Changes} values written from {Files} question set files.", changes, files.Count);
        }
    }

    private int SyncSet(QuestionSet set, QuestionSetFile file)
    {
        var changes = 0;
        changes += Set(set.Name, file.Name, v => set.Name = v);
        changes += Set(set.SourceDocument, file.SourceDocument, v => set.SourceDocument = v);
        changes += Set(set.Version, file.Version, v => set.Version = v);
        changes += Set(set.Bands, file.BandsJson(), v => set.Bands = v);

        var optionsByKey = set.Options.ToDictionary(o => o.Key);
        for (var i = 0; i < file.Options.Count; i++)
        {
            var seed = file.Options[i];
            var key = file.SharedOptionKey(seed);
            if (!optionsByKey.TryGetValue(key, out var option))
            {
                option = new QuestionOption { Key = key };
                set.Options.Add(option);
                optionsByKey[key] = option;
                changes++;
            }

            changes += SyncOption(option, seed, order: i + 1);
        }

        var questionsByKey = set.Questions.ToDictionary(q => q.Key);
        var keysInFile = new HashSet<string>();
        foreach (var seed in file.Questions)
        {
            var key = file.QuestionKey(seed);
            keysInFile.Add(key);
            if (!questionsByKey.TryGetValue(key, out var question))
            {
                question = new Question { Key = key };
                set.Questions.Add(question);
                changes++;
            }

            changes += SyncQuestion(question, seed);
        }

        // Out of the file: kept for its answers and history, but no longer listed on new or open forms.
        foreach (var question in set.Questions.Where(q => q.IsActive && q.Key.Length > 0 && !keysInFile.Contains(q.Key)))
        {
            question.IsActive = false;
            changes++;
            logger.LogInformation("Question bank: question {Key} left the seed file and is now inactive.", question.Key);
        }

        return changes;
    }

    private static int SyncQuestion(Question question, QuestionSeed seed)
    {
        var changes = 0;
        changes += Set(question.Subcategory, seed.Subcategory, v => question.Subcategory = v);
        changes += Set(question.No, seed.No, v => question.No = v);
        changes += Set(question.Order, seed.Order, v => question.Order = v);
        changes += Set(question.Section, seed.Section, v => question.Section = v);
        changes += Set(question.Group, seed.Group, v => question.Group = v);
        changes += Set(question.Topic, seed.Topic, v => question.Topic = v);
        changes += Set(question.Text, seed.Text, v => question.Text = v);
        changes += Set(question.Requirement, seed.Requirement, v => question.Requirement = v);
        changes += Set(question.ExpectedInfo, seed.ExpectedInfo, v => question.ExpectedInfo = v);
        changes += Set(question.RiskDescription, seed.RiskDescription, v => question.RiskDescription = v);
        changes += Set(question.SuggestedAction, seed.SuggestedAction, v => question.SuggestedAction = v);
        changes += Set(question.Reference, seed.Reference, v => question.Reference = v);
        changes += Set(question.IsActive, true, v => question.IsActive = v);
        return changes;
    }

    private static int SyncOption(QuestionOption option, SharedOptionSeed seed, int order)
    {
        var changes = 0;
        changes += Set(option.Label, seed.Label, v => option.Label = v);
        changes += Set(option.Meaning, seed.Meaning, v => option.Meaning = v);
        changes += Set(option.IsScored, seed.IsScored, v => option.IsScored = v);
        changes += Set(option.RequiresNote, seed.RequiresNote, v => option.RequiresNote = v);
        changes += Set(option.Order, order, v => option.Order = v);
        return changes;
    }

    /// <summary>Sets a value only when it differs, so an unchanged database is not written to. Returns 1 if changed.</summary>
    private static int Set<T>(T current, T wanted, Action<T> set)
    {
        if (EqualityComparer<T>.Default.Equals(current, wanted))
        {
            return 0;
        }

        set(wanted);
        return 1;
    }
}
