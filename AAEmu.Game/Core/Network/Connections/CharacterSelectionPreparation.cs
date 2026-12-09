using System.Diagnostics;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Models.Game.Char;

namespace AAEmu.Game.Core.Network.Connections;

/// <summary>Wait in the lobby without blocking ping replies or creating a world avatar.</summary>
internal static class CharacterSelectionPreparation
{
    internal static async Task RunAsync(GameConnection connection, Character character,
        Func<bool> ready, Func<bool> request, Action select, Action unavailable,
        TimeSpan timeout, Func<TimeSpan, Task> delay = null)
    {
        if (!connection.TryBeginCharacterSelection())
            return;
        try
        {
            if (!IsCurrent(connection, character))
                return;
            var wait = Stopwatch.StartNew();
            var requested = ready() || request();
            while (requested && !ready() && wait.Elapsed < timeout)
            {
                if (!IsCurrent(connection, character))
                    return;
                await (delay ?? Task.Delay)(TimeSpan.FromMilliseconds(250)).ConfigureAwait(false);
            }
            // Disconnect cleanup takes the same lock. A completed cold start can never
            // resurrect a character that its former connection has already removed.
            lock (connection)
            {
                if (!IsCurrent(connection, character))
                    return;
                if (requested && ready())
                    select();
                else
                    unavailable();
            }
        }
        finally
        {
            connection.EndCharacterSelection();
        }
    }

    private static bool IsCurrent(GameConnection connection, Character character) =>
        !connection.IsDisconnected && connection.State == GameState.Lobby &&
        connection.Characters.TryGetValue(character.Id, out var current) &&
        ReferenceEquals(current, character);
}
