using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>How each player holds the controllers.</summary>
public enum ControllerSetup
{
    [InspectorName("Pair (one controller per hand)")] Pair,
    [InspectorName("Single controller")] Single,
}

/// <summary>One player and the controllers they hold. Get them from <see cref="PlayerRoster"/>.</summary>
public sealed class Player
{
    internal MotionDevice left, right;
    // Frame a controller was added: that press joined the game, it must not also confirm.
    internal int changedFrame = -1;

    /// <summary>Seat, from 0. Player 1 is index 0.</summary>
    public int Index { get; internal set; }
    /// <summary>Team, from 0 (see <see cref="PlayerRoster.TeamCount"/>).</summary>
    public int Team { get; internal set; }
    public MotionDevice Left => left;
    public MotionDevice Right => right;
    public string Name => PlayerRoster.NameOf(Index);
    public Color Color => PlayerRoster.ColorOf(Index);

    /// <summary>The controller in this hand, or null.</summary>
    public MotionDevice Hand(bool leftHand) => leftHand ? left : right;
    /// <summary>The controller used for menus: the right-hand one if any, else the left.</summary>
    public MotionDevice Primary => right ?? left;
    public bool HasHand(bool leftHand) => Hand(leftHand) != null;
    /// <summary>Holds every controller the setup asks for (both hands for a pair, one for a single).</summary>
    public bool HasAllControllers => PlayerRoster.Setup == ControllerSetup.Pair ? left != null && right != null : left != null || right != null;
    /// <summary>Has its controllers and all of them are connected.</summary>
    public bool IsConnected => HasAllControllers && (left == null || left.IsConnected) && (right == null || right.IsConnected);
    public bool Owns(MotionDevice device) => device != null && (device == left || device == right);

    /// <summary>A button was pressed this frame on any of this player's controllers.</summary>
    public bool WasPressed(MotionButton button) => Pressed(left, button) || Pressed(right, button);
    /// <summary>A button was pressed this frame on the controller in this hand.</summary>
    public bool WasPressed(MotionButton button, bool leftHand) => Pressed(Hand(leftHand), button);
    /// <summary>
    /// The "confirm" button (A on the right Joy-Con and ZapBox): on the right-hand controller, or on
    /// the only controller of a single-controller player.
    /// </summary>
    public bool ConfirmPressed => changedFrame != Time.frameCount && Pressed(Primary, MotionButton.Right);
    /// <summary>A controller joined this player this frame: that press should not also count as a menu choice.</summary>
    public bool JoinedThisFrame => changedFrame == Time.frameCount;
    public bool IsHeld(MotionButton button) =>
        (left != null && left.IsConnected && left.IsPressed(button)) || (right != null && right.IsConnected && right.IsPressed(button));

    private static bool Pressed(MotionDevice device, MotionButton button) =>
        device != null && device.IsConnected && device.WasPressedThisFrame(button);

    internal void SetHand(bool leftHand, MotionDevice device)
    {
        if (device != null && device != Hand(leftHand)) changedFrame = Time.frameCount;
        if (leftHand) left = device;
        else right = device;
        if (device != null && !device.HandIsFixed) device.AssignHand(leftHand);
    }
}

/// <summary>
/// Who is playing and with which controllers. Every hand controller in the game asks this class for
/// its device (<see cref="GetDevice"/>), by player and hand.
/// <para>
/// <b>One player</b> (the default, <see cref="MaxPlayers"/> = 1): player 1 uses the pair that
/// <see cref="ControllerHub"/> picks, exactly like a single-player game always did. With
/// <see cref="ControllerSetup.Single"/>, the player uses one controller: the last one a button was
/// pressed on while <see cref="JoiningOpen"/> (right hand by default).
/// </para>
/// <para>
/// <b>Several players</b>: while <see cref="JoiningOpen"/> (the lobby), pressing any button on a free
/// controller joins. With pairs, the next controller completes the player who is missing that hand
/// (Joy-Con: its own hand; ZapBox: whichever is missing, and A on a ZapBox makes it the right hand).
/// <see cref="TeamButton"/> (Up by default) changes team; holding + or − leaves. A controller that drops out and comes back returns to its
/// player.
/// </para>
/// Configured by <see cref="MinigamePlayers"/>; minigames normally read it through that component.
/// </summary>
public static class PlayerRoster
{
    public const int MaxSupportedPlayers = 8;

    private static readonly Color[] Colors =
    {
        new Color(0.93f, 0.26f, 0.24f), // red
        new Color(0.22f, 0.52f, 0.96f), // blue
        new Color(0.30f, 0.80f, 0.32f), // green
        new Color(0.98f, 0.80f, 0.18f), // yellow
        new Color(0.66f, 0.38f, 0.92f), // purple
        new Color(0.98f, 0.55f, 0.18f), // orange
        new Color(0.20f, 0.82f, 0.85f), // cyan
        new Color(0.96f, 0.45f, 0.72f), // pink
    };

    private static readonly List<Player> players = new List<Player>();
    private static readonly List<MotionDevice> connected = new List<MotionDevice>();
    private static readonly Dictionary<MotionDevice, float> leaveHeldSince = new Dictionary<MotionDevice, float>();
    private static ControllerSetup setup;
    private static int minPlayers = 1, maxPlayers = 1, teamCount = 1;
    private static bool joining;
    private static bool inMatch;
    private static readonly List<MotionDevice> releaseScratch = new List<MotionDevice>();
    private static int refreshedFrame = -1;
    private static MotionDevice singleChoice;

    /// <summary>Players joined, left, changed controllers, hands or teams.</summary>
    public static event Action Changed;

    /// <summary>"{0}" = player number (1, 2...). Used by <see cref="Player.Name"/>.</summary>
    public static string NameFormat { get; set; } = "Jugador {0}";
    /// <summary>Seconds + or − must be held in the lobby to leave.</summary>
    public static float LeaveHoldSeconds { get; set; } = 1.2f;
    /// <summary>
    /// Button that changes team in the lobby (when there are teams). Up by default; a menu that already
    /// uses Up for something else (e.g. the player count option) picks another one.
    /// </summary>
    public static MotionButton TeamButton { get; set; } = MotionButton.Up;

    /// <summary>How a button is called on screen, e.g. "Arriba (X / flecha arriba / gatillo)".</summary>
    public static string ButtonName(MotionButton button) => button switch
    {
        MotionButton.Up => "Arriba (X / flecha arriba / gatillo)",
        MotionButton.Down => "Abajo (B / flecha abajo)",
        MotionButton.Left => "Izquierda (Y / flecha izquierda)",
        MotionButton.Right => "Derecha (A / flecha derecha)",
        MotionButton.Plus => "+",
        _ => "−",
    };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Initialize()
    {
        // Static state can survive between Play sessions when domain reload is off.
        Changed = null;
        players.Clear();
        leaveHeldSince.Clear();
        setup = ControllerSetup.Pair;
        minPlayers = maxPlayers = teamCount = 1;
        TeamButton = MotionButton.Up;
        joining = false;
        inMatch = false;
        refreshedFrame = -1;
        singleChoice = null;
        players.Add(new Player());
    }

    public static ControllerSetup Setup => setup;
    public static int MinPlayers => minPlayers;
    public static int MaxPlayers => maxPlayers;
    public static int TeamCount => teamCount;
    /// <summary>More than one player can join (lobby flow instead of the single-player sync window).</summary>
    public static bool IsMultiplayer => maxPlayers > 1;

    /// <summary>
    /// The lobby is open: free controllers join on a button press (multiplayer), or the single
    /// controller can be changed (one player, <see cref="ControllerSetup.Single"/>). Close it during a match.
    /// </summary>
    public static bool JoiningOpen
    {
        get => joining;
        set
        {
            if (joining == value) return;
            joining = value;
            leaveHeldSince.Clear();
            UpdateWantedControllers();
        }
    }

    /// <summary>
    /// A match is being played (paused included). Controllers nobody holds are then disconnected and the
    /// ZapBox scan stops, because their Bluetooth traffic delays the controllers in use (Joy-Cons too).
    /// They come back when the match ends. Set by <see cref="MinigameStartMenu"/>.
    /// </summary>
    public static bool InMatch
    {
        get => inMatch;
        set
        {
            if (inMatch == value) return;
            inMatch = value;
            UpdateWantedControllers();
        }
    }

    /// <summary>Joined players, in seat order. Always one player (player 1) in single-player games.</summary>
    public static IReadOnlyList<Player> Players
    {
        get { Refresh(); return players; }
    }

    public static int Count
    {
        get { Refresh(); return players.Count; }
    }

    public static Player Get(int index)
    {
        Refresh();
        return index >= 0 && index < players.Count ? players[index] : null;
    }

    /// <summary>The controller this player holds in this hand, or null.</summary>
    public static MotionDevice GetDevice(int playerIndex, bool leftHand) => Get(playerIndex)?.Hand(leftHand);

    public static string NameOf(int index)
    {
        try { return string.Format(NameFormat, index + 1); }
        catch (FormatException) { return NameFormat + " " + (index + 1); }
    }

    public static Color ColorOf(int index) => Colors[((index % Colors.Length) + Colors.Length) % Colors.Length];

    /// <summary>Players in this team, in seat order (fills the list; does not allocate).</summary>
    public static void GetTeam(int team, List<Player> results)
    {
        results.Clear();
        foreach (Player player in Players)
            if (player.Team == team) results.Add(player);
    }

    /// <summary>Every joined player holds all their controllers, connected, and there are enough players.</summary>
    public static bool EveryoneConnected
    {
        get
        {
            Refresh();
            if (players.Count < minPlayers) return false;
            foreach (Player player in players)
                if (!player.IsConnected) return false;
            return players.Count > 0;
        }
    }

    /// <summary>
    /// Sets how many players can play and how they hold the controllers. Called by
    /// <see cref="MinigamePlayers"/> when a minigame starts. Players already joined are kept when they fit.
    /// </summary>
    public static void Configure(ControllerSetup controllers, int min, int max, int teams)
    {
        max = Mathf.Clamp(max, 1, MaxSupportedPlayers);
        min = Mathf.Clamp(min, 1, max);
        teams = Mathf.Clamp(teams, 1, max);
        bool wasMultiplayer = IsMultiplayer;
        setup = controllers;
        minPlayers = min;
        maxPlayers = max;
        teamCount = teams;
        singleChoice = null;
        leaveHeldSince.Clear();

        if (!IsMultiplayer || !wasMultiplayer)
        {
            players.Clear();
            if (!IsMultiplayer) players.Add(new Player());
        }
        else
        {
            while (players.Count > max) players.RemoveAt(players.Count - 1);
            foreach (Player player in players)
            {
                if (setup == ControllerSetup.Single && player.left != null && player.right != null)
                    player.left = null;
                if (player.Team >= teamCount) player.Team = player.Index % teamCount;
            }
        }

        ControllerHub.ManualHandAssignment = IsMultiplayer;
        Reindex();
        refreshedFrame = -1;
        UpdateWantedControllers();
        Changed?.Invoke();
    }

    /// <summary>Removes a player (their controllers become free). Later players move up one seat.</summary>
    public static void Remove(Player player)
    {
        if (player == null || !IsMultiplayer || !players.Remove(player)) return;
        Reindex();
        UpdateWantedControllers();
        Changed?.Invoke();
    }

    /// <summary>Removes every player (multiplayer), e.g. to go back to an empty lobby.</summary>
    public static void Clear()
    {
        if (!IsMultiplayer || players.Count == 0) return;
        players.Clear();
        UpdateWantedControllers();
        Changed?.Invoke();
    }

    public static void SetTeam(Player player, int team)
    {
        if (player == null || teamCount <= 1) return;
        team = ((team % teamCount) + teamCount) % teamCount;
        if (player.Team == team) return;
        player.Team = team;
        Changed?.Invoke();
    }

    private static void Refresh()
    {
        if (refreshedFrame == Time.frameCount) return;
        refreshedFrame = Time.frameCount;
        ControllerHub.Tick();

        bool changed = IsMultiplayer ? RefreshMultiplayer() : RefreshSinglePlayer();
        if (changed)
        {
            Reindex();
            UpdateWantedControllers();
            Changed?.Invoke();
        }
        // A controller that connected during the match (e.g. while a player's one was reconnecting) is let go too.
        else if (inMatch && Time.frameCount % 30 == 0)
        {
            ReleaseUnheldControllers();
        }
    }

    // ---- One player ----------------------------------------------------------------------------

    private static bool RefreshSinglePlayer()
    {
        if (players.Count == 0) players.Add(new Player());
        Player player = players[0];
        MotionDevice left = ControllerHub.GetDevice(true);
        MotionDevice right = ControllerHub.GetDevice(false);

        MotionDevice newLeft, newRight;
        if (setup == ControllerSetup.Pair)
        {
            newLeft = left;
            newRight = right;
        }
        else
        {
            // One controller: the last one pressed in the menu; otherwise the right one, else the left.
            if (joining)
            {
                if (AnyPressed(left)) singleChoice = left;
                else if (AnyPressed(right)) singleChoice = right;
            }
            if (singleChoice != left && singleChoice != right) singleChoice = null;
            MotionDevice chosen = singleChoice != null && singleChoice.IsConnected ? singleChoice
                : right != null && right.IsConnected ? right
                : left != null && left.IsConnected ? left
                : right ?? left;
            bool chosenIsLeft = chosen != null && chosen == left;
            newLeft = chosenIsLeft ? chosen : null;
            newRight = chosen != null && !chosenIsLeft ? chosen : null;
        }

        if (player.left == newLeft && player.right == newRight) return false;
        player.left = newLeft;
        player.right = newRight;
        return true;
    }

    // ---- Several players -----------------------------------------------------------------------

    private static bool RefreshMultiplayer()
    {
        ControllerHub.GetConnectedDevices(connected);
        bool changed = ReconnectReturningControllers();
        if (joining) changed |= HandleLobbyInput();
        return changed;
    }

    /// <summary>A controller that dropped out and came back as a new device returns to its player.</summary>
    private static bool ReconnectReturningControllers()
    {
        bool changed = false;
        foreach (Player player in players)
        {
            changed |= Reconnect(player, true);
            changed |= Reconnect(player, false);
        }
        return changed;
    }

    private static bool Reconnect(Player player, bool leftHand)
    {
        MotionDevice current = player.Hand(leftHand);
        if (current == null || current.IsConnected) return false;
        string id = current.UniqueId;
        if (string.IsNullOrEmpty(id)) return false;
        foreach (MotionDevice device in connected)
        {
            if (device == current || device.UniqueId != id || OwnerOf(device) != null) continue;
            player.SetHand(leftHand, device);
            return true;
        }
        return false;
    }

    private static bool HandleLobbyInput()
    {
        bool changed = false;
        float now = Time.unscaledTime;
        for (int i = 0; i < connected.Count; i++)
        {
            MotionDevice device = connected[i];
            Player owner = OwnerOf(device);
            if (owner == null)
            {
                if (AnyPressed(device)) changed |= Join(device);
                continue;
            }

            // ZapBoxes are identical: A on the one in the left hand makes it the right hand.
            if (setup == ControllerSetup.Pair && !device.HandIsFixed && owner.left == device
                && (owner.right == null || !owner.right.HandIsFixed)
                && device.WasPressedThisFrame(MotionButton.Right))
            {
                MotionDevice other = owner.right;
                owner.SetHand(false, device);
                owner.SetHand(true, other);
                changed = true;
            }

            if (teamCount > 1 && device.WasPressedThisFrame(TeamButton))
            {
                owner.Team = (owner.Team + 1) % teamCount;
                changed = true;
            }

            // Holding + or − leaves the game.
            if (device.IsPressed(MotionButton.Plus) || device.IsPressed(MotionButton.Minus))
            {
                if (!leaveHeldSince.TryGetValue(device, out float since))
                    leaveHeldSince[device] = now;
                else if (now - since >= LeaveHoldSeconds)
                {
                    leaveHeldSince.Remove(device);
                    players.Remove(owner);
                    return true; // the list changed: stop here, the rest is read next frame
                }
            }
            else leaveHeldSince.Remove(device);
        }
        return changed;
    }

    private static bool Join(MotionDevice device)
    {
        if (setup == ControllerSetup.Pair)
        {
            // First complete a player who is missing a hand (same controller family first).
            Player target = FindPlayerMissingHand(device, sameFamily: true) ?? FindPlayerMissingHand(device, sameFamily: false);
            if (target != null)
            {
                target.SetHand(target.left == null, device);
                return true;
            }
        }
        if (players.Count >= maxPlayers) return false;

        var player = new Player { Index = players.Count, Team = SmallestTeam() };
        // A one-handed controller goes to its own hand; a ZapBox starts as the right hand.
        player.SetHand(device.HandIsFixed && device.IsLeftHand, device);
        players.Add(player);
        return true;
    }

    private static Player FindPlayerMissingHand(MotionDevice device, bool sameFamily)
    {
        foreach (Player player in players)
        {
            if (player.left != null && player.right != null) continue;
            MotionDevice held = player.Primary;
            if (held == null) continue;
            bool missingLeft = player.left == null;
            if (device.HandIsFixed && device.IsLeftHand != missingLeft) continue;
            if (sameFamily && held.Family != device.Family) continue;
            return player;
        }
        return null;
    }

    private static int SmallestTeam()
    {
        int best = 0, bestCount = int.MaxValue;
        for (int team = 0; team < teamCount; team++)
        {
            int count = 0;
            foreach (Player player in players)
                if (player.Team == team) count++;
            if (count < bestCount)
            {
                best = team;
                bestCount = count;
            }
        }
        return best;
    }

    private static Player OwnerOf(MotionDevice device)
    {
        foreach (Player player in players)
            if (player.Owns(device)) return player;
        return null;
    }

    private static void Reindex()
    {
        for (int i = 0; i < players.Count; i++) players[i].Index = i;
    }

    /// <summary>
    /// ZapBox scanning and connected-but-unused controllers slow the controllers in use down (they share the
    /// Bluetooth radio, Joy-Cons included). Outside a match: scan for every seat (multiplayer lobby) or one
    /// pair, so another family can be picked up. During a match: scan only for the players' own controllers
    /// (to reconnect them) and disconnect every controller nobody holds.
    /// </summary>
    private static void UpdateWantedControllers()
    {
        int perPlayer = setup == ControllerSetup.Pair ? 2 : 1;
        if (!inMatch)
        {
            ControllerHub.ClearReleasedControllers();
            if (!IsMultiplayer) ControllerHub.SetWantedControllers(2);
            else if (joining) ControllerHub.SetWantedControllers(maxPlayers * perPlayer);
            else SetWantedToHeld();
            return;
        }
        SetWantedToHeld();
        ReleaseUnheldControllers();
    }

    private static void SetWantedToHeld()
    {
        foreach (ControllerFamily family in ControllerHub.AvailableFamilies)
        {
            int held = 0;
            foreach (Player player in players)
            {
                if (player.left != null && player.left.Family == family) held++;
                if (player.right != null && player.right.Family == family) held++;
            }
            ControllerHub.SetWantedControllers(family, held);
        }
    }

    private static void ReleaseUnheldControllers()
    {
        ControllerHub.GetConnectedDevices(releaseScratch);
        foreach (MotionDevice device in releaseScratch)
            if (OwnerOf(device) == null) ControllerHub.ReleaseController(device);
    }

    private static readonly MotionButton[] AllButtons = (MotionButton[])Enum.GetValues(typeof(MotionButton));

    private static bool AnyPressed(MotionDevice device)
    {
        if (device == null || !device.IsConnected) return false;
        foreach (MotionButton button in AllButtons)
            if (device.WasPressedThisFrame(button)) return true;
        return false;
    }
}
