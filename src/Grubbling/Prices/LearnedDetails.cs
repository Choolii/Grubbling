using Grubbling.Executor;

namespace Grubbling.Prices;

// What a learned price sensor is written down with: the recipe's description, its shape, and whether the integration's
// documentation was the help that made the recipe pass. The preview carries that note only when the documentation was used.
public static class LearnedDetails
{
    public static List<LogDetail> Of(LearnResult learned)
    {
        var documentation = learned.Preview.Note == PriceRecipeLearner.DocumentationNote ? "it helped" : "not needed";

        return
        [
            new LogDetail("Description", learned.Recipe.Description.TrimEnd('.')),
            new LogDetail("Shape", learned.Recipe.Shape),
            new LogDetail("Documentation", documentation)
        ];
    }
}
