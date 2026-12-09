using AAEmu.Game.Models.Game.CashShop;
using AAEmu.Game.Services.Mcp;
using Asgard.Companion;

namespace AAEmu.UnitTests.Services;

public class CompanionExpansionTests
{
    [Test]
    public async Task RuntimeConnections_FollowPartOrderAndCloseTheCycle()
    {
        CompanionPoint[][] parts=[[new(0,0),new(2000,0)],[new(4000,0),new(8000,0)]];
        var connections=CompanionRoutePlanner.CyclicConnections(parts);
        await Assert.That(connections.Length).IsEqualTo(2);
        await Assert.That(connections[0][0]).IsEqualTo(parts[0][^1]);
        await Assert.That(connections[0][1]).IsEqualTo(parts[1][0]);
        await Assert.That(connections[1][1]).IsEqualTo(parts[0][0]);
        await Assert.That(CompanionRoutePlanner.CyclicConnections([]).Length).IsEqualTo(0);
        await Assert.That(CompanionRoutePlanner.CyclicConnections([[]]).Length).IsEqualTo(0);
    }
    [Test]
    public async Task Planner_UsesExplicitRuntimeConnectionsWithoutGuessingAcrossGaps()
    {
        CompanionPoint[][] parts=[[new(0,0),new(2000,0)],[new(4000,0),new(8000,0)]];
        var route=new CompanionRoute(1,"Cyclic","Luftschiff","main_world",20,parts,[parts[0][0],parts[1][^1]],true);
        var missing=CompanionRoutePlanner.Plan("main_world",parts[0][0],parts[1][^1],[route],true);
        await Assert.That(missing.Legs.Length).IsEqualTo(0);
        var connected=route with{Connections=CompanionRoutePlanner.CyclicConnections(parts)};
        var plan=CompanionRoutePlanner.Plan("main_world",parts[0][0],parts[1][^1],[connected],true);
        await Assert.That(plan.Meters).IsEqualTo(8000d);
        await Assert.That(plan.Legs.Single(l=>l.Mode.StartsWith("Luftschiff")).Points)
            .IsEquivalentTo(new CompanionPoint[]{new(0,0),new(2000,0),new(4000,0),new(8000,0)});
        var foreign=CompanionRoutePlanner.Plan("arche_mall_world",parts[0][0],parts[1][^1],[connected],true);
        await Assert.That(foreign.Legs.Length).IsEqualTo(0);
    }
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
        await Assert.That(plan.Legs.Any(l=>l.Mode.StartsWith("Luftschiff"))).IsTrue();
        await Assert.That(plan.Legs.Single(l=>l.Mode.StartsWith("Luftschiff")).Points.Length).IsEqualTo(3);
        var other=CompanionRoutePlanner.Plan("arche_mall_world",start,end,[route],true);
        await Assert.That(other.Legs.Length).IsEqualTo(0);
        var direct=CompanionRoutePlanner.Plan("main_world",start,end,[route],false,[new(1,"main_world",[start,end])]);
        await Assert.That(direct.Meters).IsEqualTo(10000d);
    }
    [Test]
    public async Task Planner_ConnectsTransportStopsAndTheLastFootLeg()
    {
        var route=new CompanionRoute(1,"Carriage","Kutsche","main_world",20,
            [[new(100,0),new(9000,0)]],[new(100,0),new(9000,0)]);
        var plan=CompanionRoutePlanner.Plan("main_world",new(0,0),new(9200,0),[route],true);
        await Assert.That(plan.Legs.Length).IsEqualTo(4);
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

    [Test]
    public async Task Streets_FollowBendsAndRejectLongOffRoadShortcuts()
    {
        CompanionStreet[] roads=[new(1,"main_world",[new(0,0),new(0,1000),new(1000,1000),new(1000,0)])];
        var p=CompanionRoutePlanner.Plan("main_world",new(0,0),new(1000,0),[],false,roads);
        await Assert.That(p.Meters).IsEqualTo(3000d);
        await Assert.That(p.Legs.All(l=>l.Mode=="Zu Fuß · Straße")).IsTrue();
        var offroad=CompanionRoutePlanner.Plan("main_world",new(-5000,0),new(1000,0),[],true,roads);
        await Assert.That(offroad.Legs.Length).IsEqualTo(0);
        await Assert.That(offroad.Message).Contains("Keine durchgängige");
    }
    [Test]
    public async Task Streets_SplitInteriorAnchorsAndRealIntersections()
    {
        CompanionStreet[] roads=[new(1,"main_world",[new(0,0),new(1000,0)]),new(2,"main_world",[new(500,-500),new(500,500)])];
        var same=CompanionRoutePlanner.Plan("main_world",new(400,0),new(600,0),[],false,roads);
        await Assert.That(same.Meters).IsEqualTo(200d);
        var turn=CompanionRoutePlanner.Plan("main_world",new(400,0),new(500,400),[],false,roads);
        await Assert.That(turn.Meters).IsEqualTo(500d);
    }
    [Test]
    public async Task Streets_TransferPenaltyAvoidsPointlessShortRide()
    {
        CompanionStreet[] roads=[new(1,"main_world",[new(0,0),new(2000,0)])];
        var vehicle=new CompanionRoute(1,"Short bus","Kutsche","main_world",10,[[new(500,0),new(1000,0)]],[new(500,0),new(1000,0)]);
        var p=CompanionRoutePlanner.Plan("main_world",new(0,0),new(2000,0),[vehicle],true,roads);
        await Assert.That(p.Legs.All(l=>!l.Mode.StartsWith("Kutsche")&&!l.Mode.StartsWith("Einstieg"))).IsTrue();
    }
    [Test]
    public async Task MapNavigation_UsesSpecificDescendantInsideOverlappingContinents()
    {
        CompanionMap[] maps=[new("w2","World","main_world","",0,0,1000,1000,928,556),
            new("w3","West","main_world","w2",0,0,800,1000,928,556),
            new("w4","East","main_world","w2",200,0,800,1000,928,556),
            new("z1","West region","main_world","w3",250,400,100,100,928,556),
            new("s1","West city","main_world","z1",280,430,10,10,928,556)];
        await Assert.That(CompanionMapNavigation.Detail(maps,maps[0],new(285,435))?.Key).IsEqualTo("w3");
        await Assert.That(CompanionMapNavigation.Detail(maps,maps[1],new(285,435))?.Key).IsEqualTo("z1");
        await Assert.That(string.Join('/',CompanionMapNavigation.Breadcrumb(maps,maps[4]).Select(m=>m.Key))).IsEqualTo("w2/w3/z1/s1");
    }
}
