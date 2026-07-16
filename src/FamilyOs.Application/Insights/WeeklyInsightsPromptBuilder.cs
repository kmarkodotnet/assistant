using System.Globalization;
using System.Text;

namespace FamilyOs.Application.Insights;

/// <summary>Pure, side-effect-free prompt construction (07-llm-melyebb-integracio C3) —
/// deliberately independent of IAiProvider/DB so it's directly unit-testable.</summary>
public static class WeeklyInsightsPromptBuilder
{
    public static string BuildSystemPrompt()
    {
        var sb = new StringBuilder();
        sb.AppendLine("Te a Family OS heti észrevétel-generátora vagy. A felhasználó ezen a héten történt");
        sb.AppendLine("eseményeit (új dokumentumok, közelgő határidők, pénzügyi összesítés) kapod meg — ebből");
        sb.AppendLine("kell LEGFELJEBB 3 rövid, hasznos, magyar nyelvű észrevételt megfogalmaznod.");
        sb.AppendLine();
        sb.AppendLine("SZIGORÚ SZABÁLYOK:");
        sb.AppendLine("- MINDEN észrevételhez add meg a hozzá tartozó tétel(ek) ID-ját a \"sourceIds\" tömbben —");
        sb.AppendLine("  PONTOSAN úgy, ahogy alább szerepel. Ha egy észrevételhez nincs konkrét, alább felsorolt");
        sb.AppendLine("  tétel, NE fogalmazd meg — kihagyás jobb, mint kitalált hivatkozás.");
        sb.AppendLine("- SOHA ne találj ki adatot, számot vagy dátumot, ami nincs az alábbi listákban.");
        sb.AppendLine("- Ha egy észrevétel egy KONKRÉT, végrehajtható teendőt javasol (pl. emlékeztető beállítása");
        sb.AppendLine("  egy közelgő határidőhöz), add meg a \"suggestedCommand\" mezőben egy magyar, természetes");
        sb.AppendLine("  nyelvű parancsként (pl. \"Állíts be emlékeztetőt a gázszámla határidejére 1 nappal előtte\").");
        sb.AppendLine("  Ha az észrevétel csak tájékoztató (nincs javasolt teendő), a \"suggestedCommand\" legyen null.");
        sb.AppendLine("- Ha a heti adatokban semmi érdemi/észrevételre méltó nincs, adj vissza üres listát.");
        sb.AppendLine();
        sb.AppendLine("A válaszod KIZÁRÓLAG egyetlen JSON objektum legyen, más szöveg nélkül, PONTOSAN ez a séma:");
        sb.AppendLine("""{"insights":[{"text":"...","sourceIds":["<ID>"],"suggestedCommand":"..."}]}""");
        return sb.ToString();
    }

    public static string BuildUserPrompt(WeeklyInsightsInputData input)
    {
        var sb = new StringBuilder();

        if (input.NewDocuments.Count > 0)
        {
            sb.AppendLine("Új dokumentumok ezen a héten:");
            foreach (var d in input.NewDocuments)
                sb.AppendLine(CultureInfo.InvariantCulture, $"- ID: {d.Id} · \"{d.Title}\" · feltöltve: {d.CreatedUtc:yyyy-MM-dd}");
            sb.AppendLine();
        }

        if (input.UpcomingDeadlines.Count > 0)
        {
            sb.AppendLine("Közelgő határidők:");
            foreach (var d in input.UpcomingDeadlines)
                sb.AppendLine(CultureInfo.InvariantCulture, $"- ID: {d.Id} · \"{d.Title}\" · esedékes: {d.DueDateUtc:yyyy-MM-dd} · kategória: {d.Category}");
            sb.AppendLine();
        }

        if (input.FinancialSummary is { } fs)
        {
            sb.AppendLine(CultureInfo.InvariantCulture,
                $"Pénzügyi összesítés ezen a héten: {fs.Total:N0} {fs.Currency}, {fs.Count} tétel.");
            sb.AppendLine(CultureInfo.InvariantCulture, $"A pénzügyi tételek ID-jai: {string.Join(", ", fs.RecordIds)}");
            sb.AppendLine();
        }

        if (input.IsEmpty)
            sb.AppendLine("Ezen a héten nem történt semmi érdemi esemény.");

        return sb.ToString();
    }
}
