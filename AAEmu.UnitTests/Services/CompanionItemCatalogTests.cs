using System.Text.Json;
using AAEmu.Game.Services.Companion;
using Asgard.Companion;

namespace AAEmu.UnitTests.Services;

public sealed class CompanionItemCatalogTests
{
    [Test]
    public async Task Languages_LocalizeNamesDescriptionsRecipes_WhilePreservingIdentityAndAmounts()
    {
        var root=Path.Combine(Path.GetTempPath(),"journal-languages-"+Guid.NewGuid());Directory.CreateDirectory(root);
        try
        {
            var log=new CompanionItem(1,"Log",1,1,"Materials",100,"Unbound",true,false);
            var wood=log with{Id=2,Name="Lumber",RecipeCount=1};
            var recipe=new CompanionRecipe(7,"Lumber","Logging",100,"Sawmill",5,10000,1,[new(1,3)],[new(2,1)]);
            var german=new CompanionCatalogLanguage(new(){[2]="Bauholz"},new(){[2]="Verarbeitetes Holz"},new(){[7]="Bauholz herstellen"},new(){["Logging"]="Holzfällen"});
            File.WriteAllText(Path.Combine(root,"items.json"),JsonSerializer.Serialize(new CompanionCatalog([log,wood],new(){[2]="Processed wood"},[recipe],"fixture",new(){["de"]=german})));
            var catalog=new CompanionItemCatalog(root);
            await Assert.That(catalog.Items(new("Bauholz",Language:"de")).Entries.Single().Id).IsEqualTo(2u);
            await Assert.That(catalog.Items(new("Lumber",Language:"de")).Entries.Single().Name).IsEqualTo("Bauholz");
            await Assert.That(catalog.Items(new("Bauholz",Language:"en")).Total).IsEqualTo(0);
            var detail=catalog.Detail(2,"de");
            await Assert.That(detail.Description).IsEqualTo("Verarbeitetes Holz");
            await Assert.That(detail.Item.Category).IsEqualTo("Materials");
            await Assert.That(detail.Recipes.Single().Name).IsEqualTo("Bauholz herstellen");
            await Assert.That(detail.Recipes.Single().Materials.Single().Amount).IsEqualTo(3);
            await Assert.That(detail.RelatedItems.Single(i=>i.Id==1).Name).IsEqualTo("Log");
            await Assert.That(catalog.Detail(2,"en").Item.Name).IsEqualTo("Lumber");
        }
        finally{Directory.Delete(root,true);}
    }
    [Test]
    public async Task Recipes_JoinProductsMaterialsAndDistinctCrafts_WithoutChangingQuantities()
    {
        var root=Path.Combine(Path.GetTempPath(),"journal-"+Guid.NewGuid());Directory.CreateDirectory(root);
        try
        {
            var log=new CompanionItem(1,"Log",1,1,"Materials",100,"Unbound",true,false);
            var wood=log with{Id=2,Name="Lumber",RecipeCount=1};
            var test=log with{Id=3,Name="Internal fixture",Internal=true};
            var recipe=new CompanionRecipe(7,"Lumber","Logging",100,"Sawmill",5,10000,1,[new(1,3)],[new(2,1)]);
            File.WriteAllText(Path.Combine(root,"items.json"),JsonSerializer.Serialize(new CompanionCatalog([log,wood,test],new(){[2]="Processed wood"},[recipe],"fixture")));
            var catalog=new CompanionItemCatalog(root);
            await Assert.That(catalog.Items(new()).Total).IsEqualTo(2);
            await Assert.That(catalog.Items(new(Craftable:true)).Entries.Single().Id).IsEqualTo(2u);
            await Assert.That(catalog.Items(new("3")).Entries.Single().Internal).IsTrue();
            await Assert.That(catalog.Items(new(IncludeInternal:true)).Total).IsEqualTo(3);
            var product=catalog.Detail(2);var material=catalog.Detail(1);
            await Assert.That(product.Recipes.Single().Materials.Single().Amount).IsEqualTo(3);
            await Assert.That(material.UsedIn.Single().Products.Single().ItemId).IsEqualTo(2u);
            await Assert.That(product.RelatedItems.Select(x=>x.Id).Distinct().Count()).IsEqualTo(2);
            await Assert.That(catalog.Detail(999)).IsNull();
            await Assert.That(catalog.Icon(999)).IsNull();
        }
        finally{Directory.Delete(root,true);}
    }
}
