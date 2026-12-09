using Isdlc.Application.Projects.Dtos;
using Isdlc.Domain.Projects;

namespace Isdlc.Application.Tests.Common;

/// <summary>A rejection or postponement for tests; every test changes only what it checks.</summary>
public static class TestDecisions
{
    public static readonly DateOnly DecisionDate = new(2026, 11, 13);

    public static RequestDecisionFormDto Form(string explanation = "Ekip kapasitesi yıl sonuna kadar dolu.") => new()
    {
        DecisionDate = DecisionDate,
        Explanation = explanation,
    };
}
