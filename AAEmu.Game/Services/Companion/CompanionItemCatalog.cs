using System.Text.Json;
using Asgard.Companion;

namespace AAEmu.Game.Services.Companion;

/// <summary>Immutable read-only journal generated from matching gameplay/client metadata.</summary>
public sealed class CompanionItemCatalog
{
    private readonly Dictionary<uint, CompanionItem> _items;
    private readonly Dictionary<uint, string> _descriptions;
    private readonly Dictionary<uint, CompanionRecipe[]> _products, _materials;
    private readonly string _iconRoot;
    private readonly Dictionary<string,CompanionCatalogLanguage> _languages;
    public CompanionItemCatalog(string directory)
    {
        var catalog=JsonSerializer.Deserialize<CompanionCatalog>(File.ReadAllText(Path.Combine(directory,"items.json")))
            ?? throw new InvalidDataException("Empty item journal");
        _items=catalog.Items.ToDictionary(x=>x.Id);
        _descriptions=catalog.Descriptions;
        _languages=catalog.Languages??[];
        _products=Index(catalog.Recipes,r=>r.Products);
        _materials=Index(catalog.Recipes,r=>r.Materials);
        _iconRoot=Path.GetFullPath(Path.Combine(directory,"Icons"));
    }
    private static Dictionary<uint, CompanionRecipe[]> Index(CompanionRecipe[] recipes, Func<CompanionRecipe, CompanionIngredient[]> select) =>
        recipes.SelectMany(r=>select(r).Select(i=>i.ItemId).Distinct().Select(id=>(id,r)))
            .GroupBy(x=>x.id).ToDictionary(g=>g.Key,g=>g.Select(x=>x.r).OrderBy(r=>r.Proficiency).ThenBy(r=>r.Id).ToArray());
    public CompanionPage<CompanionItem> Items(CompanionQuery query)
    {
        var exact=uint.TryParse(query.Search,out var id);
        var entries=_items.Values.Where(x=>(query.IncludeInternal || !x.Internal || exact && x.Id==id) &&
            (!query.Craftable || x.RecipeCount>0) && (query.Category=="all" || x.Category==query.Category) &&
            (query.Search.Length==0 || x.Name.Contains(query.Search,StringComparison.OrdinalIgnoreCase) ||
                Name(x.Id,query.Language,x.Name).Contains(query.Search,StringComparison.OrdinalIgnoreCase) || exact && x.Id==id))
            .Select(x=>Localize(x,query.Language))
            .OrderBy(x=>x.Name,StringComparer.OrdinalIgnoreCase).ThenBy(x=>x.Id).ToArray();
        var page=Math.Min(query.Page,Math.Max(1,(entries.Length+query.PageSize-1)/query.PageSize));
        return new(entries.Skip((page-1)*query.PageSize).Take(query.PageSize).ToArray(),entries.Length,page,query.PageSize,DateTimeOffset.UtcNow);
    }
    public string Name(uint id,string language,string fallback)=>_languages.GetValueOrDefault(language)?.Names.GetValueOrDefault(id)??fallback;
    public CompanionItem Find(uint id,string language="en") => _items.TryGetValue(id,out var item) ? Localize(item,language) : null;
    private CompanionItem Localize(CompanionItem item,string language)=>item with{Name=Name(item.Id,language,item.Name)};
    private CompanionRecipe Localize(CompanionRecipe recipe,string language)
    {
        var values=_languages.GetValueOrDefault(language);if(values is null)return recipe;
        return recipe with{Name=values.Recipes.GetValueOrDefault(recipe.Id)??recipe.Name,
            Profession=values.Texts.GetValueOrDefault(recipe.Profession)??recipe.Profession,
            Workbench=values.Texts.GetValueOrDefault(recipe.Workbench)??recipe.Workbench};
    }
    public CompanionItemDetail Detail(uint id,string language="en")
    {
        if(!_items.TryGetValue(id,out var item))return null;
        var recipes=_products.GetValueOrDefault(id)??[];
        var used=_materials.GetValueOrDefault(id)??[];
        var related=recipes.Concat(used).SelectMany(r=>r.Materials.Concat(r.Products)).Select(i=>i.ItemId).Distinct()
            .Where(_items.ContainsKey).Select(i=>Localize(_items[i],language)).ToArray();
        return new(Localize(item,language),_languages.GetValueOrDefault(language)?.Descriptions.GetValueOrDefault(id)??_descriptions.GetValueOrDefault(id)??"",
            recipes.Select(r=>Localize(r,language)).ToArray(),used.Select(r=>Localize(r,language)).ToArray(),related);
    }
    public string Icon(uint id)
    {
        // Numeric IDs only. Never accept a client-supplied path.
        var file=Path.Combine(_iconRoot,id+".png");
        return File.Exists(file)?file:null;
    }
}
