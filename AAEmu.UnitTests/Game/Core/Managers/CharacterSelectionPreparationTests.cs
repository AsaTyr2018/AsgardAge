using System.Net;
using System.Net.Sockets;
using AAEmu.Commons.Network.Core;
using AAEmu.Game.Core.Network.Connections;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Core.Packets.C2G;
using AAEmu.UnitTests.Utils.Mocks;

namespace AAEmu.UnitTests.Game.Core.Managers;

public class CharacterSelectionPreparationTests
{
    private sealed class Session : ISession
    {
        public IPAddress Ip => IPAddress.Loopback;
        public uint SessionId => 1;
        public Socket Socket => null;
        public void SendPacket(byte[] packet) { }
        public void AddAttribute(string name, object attribute) { }
        public object GetAttribute(string name) => null;
        public void ClearAttribute(string name) { }
        public void Close() { }
    }

    private static (GameConnection Connection, CharacterMock Character) Create()
    {
        var connection = new GameConnection(new Session()) { State = GameState.Lobby };
        var character = new CharacterMock { Id = 42, Name = "Player" };
        connection.Characters.Add(character.Id, character);
        return (connection, character);
    }

    [Test]
    public async Task ColdSelection_ReturnsToNetworkLoopAndSelectsOnceAfterReady()
    {
        var (connection, character) = Create();
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ready = false; var requests = 0; var selected = 0;
        var pending = CharacterSelectionPreparation.RunAsync(connection, character, () => ready,
            () => { requests++; return true; }, () => selected++, () => throw new Exception("Unexpected failure"),
            TimeSpan.FromMinutes(1), _ => resume.Task);
        await Assert.That(pending.IsCompleted).IsFalse();
        await Assert.That(connection.ActiveChar).IsNull();
        await Assert.That(connection.State).IsEqualTo(GameState.Lobby);
        await CharacterSelectionPreparation.RunAsync(connection, character, () => ready,
            () => { requests++; return true; }, () => selected++, () => { }, TimeSpan.Zero);
        await Assert.That(requests).IsEqualTo(1);
        ready = true; resume.SetResult(); await pending;
        await Assert.That(selected).IsEqualTo(1);
    }

    [Test]
    public async Task DisconnectWhileWaiting_NeverCreatesOrRevivesAvatar()
    {
        var (connection, character) = Create();
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ready = false; var selected = 0; var failed = 0;
        var pending = CharacterSelectionPreparation.RunAsync(connection, character, () => ready, () => true,
            () => selected++, () => failed++, TimeSpan.FromMinutes(1), _ => resume.Task);
        connection.MarkDisconnected(); ready = true; resume.SetResult(); await pending;
        await Assert.That(selected).IsEqualTo(0);
        await Assert.That(failed).IsEqualTo(0);
        // A late packet is ignored before it can touch world managers or set IsOnline.
        new CSNotifyInGamePacket { Connection = connection }.Execute();
        await Assert.That(connection.ActiveChar).IsNull();
    }

    [Test]
    public async Task ReplacedLobbyCharacter_InvalidatesPendingSelection()
    {
        var (connection, character) = Create();
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ready = false; var selected = 0;
        var pending = CharacterSelectionPreparation.RunAsync(connection, character, () => ready, () => true,
            () => selected++, () => { }, TimeSpan.FromMinutes(1), _ => resume.Task);
        connection.Characters[character.Id] = new CharacterMock { Id = character.Id };
        ready = true; resume.SetResult(); await pending;
        await Assert.That(selected).IsEqualTo(0);
    }

    [Test]
    public async Task TimeoutOrRefusedHost_NeverSelectsAndReleasesReservation()
    {
        var (connection, character) = Create(); var selected = 0; var failed = 0;
        await CharacterSelectionPreparation.RunAsync(connection, character, () => false, () => true,
            () => selected++, () => failed++, TimeSpan.Zero);
        await CharacterSelectionPreparation.RunAsync(connection, character, () => false, () => false,
            () => selected++, () => failed++, TimeSpan.Zero);
        await Assert.That(selected).IsEqualTo(0);
        await Assert.That(failed).IsEqualTo(2);
        await CharacterSelectionPreparation.RunAsync(connection, character, () => true,
            () => throw new Exception("Ready host must not start again"), () => selected++, () => { }, TimeSpan.Zero);
        await Assert.That(selected).IsEqualTo(1);
    }
}
