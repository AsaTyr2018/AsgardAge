using AAEmu.Game.Models.Game.CashShop;
using AAEmu.Game.Services.Mcp;
using Asgard.Companion;

namespace AAEmu.UnitTests.Services;

public class CompanionExpansionTests
{
    [Test]
    public async Task MahadeviProjection_UsesNativeBoundsAndInvertedY()
    {
        var m = new CompanionMap("z9","Mahadevi","main_world","w4",17014.15385,7378.051282,4642.461538,2784.820513,928,556);
        var p = new CompanionPoint(19102.13335,9130.46183);
        var uv = CompanionRoutePlanner.Project(m,p);
        await Assert.That(Math.Abs(uv.X * 928 - 417.3745) < 0.02).IsTrue();
        await Assert.That(Math.Abs(uv.Y * 556 - 206.1246) < 0.02).IsTrue();
        var restored = CompanionRoutePlanner.Unproject(m,uv.X,uv.Y);
        await Assert.That(CompanionRoutePlanner.Distance(p,restored) < .001).IsTrue();
    }
    [Test]
    public async Task Planner_UsesTransportGeometryAndDoesNotCrossWorlds()
    {
        var start=new CompanionPoint(0,0);var end=new CompanionPoint(10000,0);
        var route=new CompanionRoute(1,"Airship","Luftschiff","main_world",20,
            [[start,new(5000,100),end]],[start,end]);
        var plan=CompanionRoutePlanner.Plan("main_world",start,end,[route],true);
        await Assert.That(plan.Legs.Single().Mode.StartsWith("Luftschiff")).IsTrue();
        await Assert.That(plan.Legs[0].Points.Length).IsEqualTo(3);
        var other=CompanionRoutePlanner.Plan("arche_mall_world",start,end,[route],true);
        await Assert.That(other.Legs.Single().Mode).IsEqualTo("Zu Fuß · Luftlinie");
        var direct=CompanionRoutePlanner.Plan("main_world",start,end,[route],false);
        await Assert.That(direct.Meters).IsEqualTo(10000d);
    }
    [Test]
    public async Task Planner_ConnectsTransportStopsAndTheLastFootLeg()
    {
        var route=new CompanionRoute(1,"Carriage","Kutsche","main_world",20,
            [[new(100,0),new(9000,0)]],[new(100,0),new(9000,0)]);
        var plan=CompanionRoutePlanner.Plan("main_world",new(0,0),new(9200,0),[route],true);
        await Assert.That(plan.Legs.Length).IsEqualTo(3);
        await Assert.That(plan.Legs[^1].Meters).IsEqualTo(200d);
    }
    [Test]
    public async Task Loyalty_TargetRetryDoesNotGrantTwice_StaleSpendingRefused()
    {
        var balance=37;var writes=0;
        bool Credit(int delta){balance+=delta;writes++;return true;}
        var receipt=LoyaltyAdministration.Apply(37,3037,()=>balance,Credit);
        await Assert.That(receipt.After).IsEqualTo(3037);
        await Assert.That(LoyaltyAdministration.Apply(37,3037,()=>balance,Credit).Changed).IsFalse();
        await Assert.That(writes).IsEqualTo(1);
        balance-=250;
        Assert.Throws<InvalidOperationException>(()=>LoyaltyAdministration.Apply(3037,6037,()=>balance,Credit));
        await Assert.That(balance).IsEqualTo(2787);
    }
    [Test]
    public async Task SkuWireAndPurchaseIndex_UseStablePositionThenSkuOrder()
    {
        var item=new IcsItem();
        item.Skus[9]=new IcsSku { Sku=9,Position=1,ItemId=31892,ItemCount=50 };
        item.Skus[5]=new IcsSku { Sku=5,Position=0,ItemId=31892,ItemCount=10 };
        item.Skus[6]=new IcsSku { Sku=6,Position=0,ItemId=31892,ItemCount=25 };
        await Assert.That(string.Join(',',item.OrderedSkus.Select(s=>s.Sku))).IsEqualTo("5,6,9");
        await Assert.That(item.FirstSku.ItemCount).IsEqualTo(10u);
    }
}
