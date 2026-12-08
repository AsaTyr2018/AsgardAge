namespace Asgard.Companion;

public static class CompanionProjectPresentation
{
    public static CompanionProject Display(CompanionProject project,string language)
    {
        if(language is not ("en" or "de"))throw new ArgumentException("Unsupported language",nameof(language));
        var translations=project.Translations?.GetValueOrDefault(language);
        string Text(string value)=>translations?.GetValueOrDefault(value)??value;
        // Status/priority/IDs/dependencies remain protocol values. Exact text matches prevent
        // old translations from concealing newer GM notes or validation results.
        return project with{Tasks=project.Tasks.Select(t=>t with{Milestone=Text(t.Milestone),Title=Text(t.Title),
            Detail=Text(t.Detail),Validation=Text(t.Validation)}).ToArray(),Translations=null};
    }
}
