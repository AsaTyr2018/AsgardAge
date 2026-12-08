using System.Text.Json;
using System.Text;
using AAEmu.Commons.IO;
using Asgard.Companion;

namespace AAEmu.Game.Services.Companion;

public static class CompanionProjectStore
{
    private static readonly object Sync = new();
    private static string PathName => Path.Combine(FileManager.AppPath,"Data","Companion","project.json");
    public static CompanionProject Read() => JsonSerializer.Deserialize<CompanionProject>(File.ReadAllText(PathName,new UTF8Encoding(false,true)))
        ?? throw new IOException("Project plan missing");
    public static CompanionProjectTask Update(string id, string expectedStatus, string status, string validation)
    {
        if (status is not ("Offen" or "In Arbeit" or "Testbereit" or "Erledigt") ||
            id?.Length is not (>= 1 and <= 40) || validation?.Length > 2000)
            throw new ArgumentException("Invalid project task update");
        lock(Sync)
        {
            var project=Read();var old=project.Tasks.SingleOrDefault(t=>t.Id==id)
                ?? throw new InvalidOperationException("Unknown task");
            if(old.Status!=expectedStatus)throw new InvalidOperationException("Task status changed; read plan before updating");
            var updated=old with {Status=status,Validation=validation??old.Validation};
            var next=project with {UpdatedAt=DateTimeOffset.UtcNow,Tasks=project.Tasks.Select(t=>t.Id==id?updated:t).ToArray()};
            var temporary=PathName+".new";File.WriteAllText(temporary,JsonSerializer.Serialize(next,new JsonSerializerOptions{WriteIndented=true}));
            File.Move(temporary,PathName,true);return updated;
        }
    }
}
