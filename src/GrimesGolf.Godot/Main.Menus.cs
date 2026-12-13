using Godot;
using GrimesGolf.Core;
using GrimesGolf.Core.Course;
using GrimesGolf.Core.Monitors;
using GrimesGolf.Core.Storage;

namespace GrimesGolf.Game;

/// <summary>
/// The main menu (New Round, Resume Round, Driving Range, History, Settings, Quit) and the in-game menu (Settings, holes,
/// players, restart and end the game, camera, physics, monitor).
/// </summary>
public partial class Main
{
    private void SetupMainMenu()
    {
        var menu = _hud.MainMenu;
        menu.StartCourse += StartNewGame;
        menu.ResumePressed += ResumeGame;
        menu.RangePressed += () => { _hud.ShowMainMenu(false); EnterRange(); };
        menu.PracticePressed += StartPractice;
        menu.ClosestToPinStarted += StartClosestToPin;
        menu.HistoryPressed += OpenHistory;
        _hud.History.Closed += () => { if (_hud.MainMenu.IsOpen) _hud.MainMenu.ShowHome(); };
        menu.QuitPressed += Quit;
        // The bar along the top of every menu page (Settings and History too): the monitor, the home player, Settings.
        TopBar.MonitorPressed += _hud.ToggleDrawer;
        TopBar.PlayerPressed += () => { OpenHomePlayer(); _hud.Home.MoveToFront(); };
        TopBar.SettingsPressed += () =>
        {
            if (_hud.SettingsOpen) return;
            if (_hud.History.IsOpen) _hud.History.Close();
            OpenSettings();
        };
        menu.CourseStatsWanted += LoadCourseStats;
        menu.CourseSummariesWanted += LoadCourseSummaries;
        menu.PlayersEdited += EditMenuPlayers;
        // Game Setup's Putting row is the auto-putting house rule.
        menu.PuttingPicked += auto => SaveSettingsAlways(_settings with { HouseRules = _settings.Rules with { AutoPutt = auto } });
        menu.GuestSaved += SaveMenuGuest;
    }

    /// <summary>
    /// The main menu, over the range: a course being played is put away (its round is saved, for Resume Round).
    /// </summary>
    private void ShowMainMenu()
    {
        if (_online != null) { LeaveOnline(); return; }   // which comes back here once online play is put away
        if (_outcome != null) FinishShot();
        if (_courseMode) { SaveRound(); EnterRange(); }
        _hud.ShowMainMenu(true);
        var courses = CourseLibrary.All.Select(e => new CourseCard(e.Name, e.Description, e.Pack.ShownName, e.Pack.Place)).ToList();
        _hud.MainMenu.Open(ResumeText(), courses, _courseIndex, _settings.Golfers, _settings.SavedPlayers, _settings.Home?.Name, _settings.Setup);
        _hud.MainMenu.SetClosestToPin(_settings.ClosestToPin);
        ShowHomeHistory();
    }

    /// <summary>The home screen's Stats (the home player's) and Recent rounds (the last few finished, as the home player played them).</summary>
    private void ShowHomeHistory()
    {
        if (_data == null) return;
        string? home = _settings.Home?.Name;
        try
        {
            var rounds = _data.LoadRounds();
            _hud.MainMenu.SetRecentRounds(rounds.Select(r => RecentRound.Of(r, home, DateTime.Now)).OfType<RecentRound>().Take(HomeScreen.RecentCount).ToList());
            _hud.MainMenu.SetStats(home == null ? PlayerStats.Empty : PlayerStats.Of(rounds, _data.LoadShots(), home), home);
        }
        catch (Exception ex)
        {
            Log($"Recent rounds and stats couldn't be read: {ex.Message}");
        }
    }

    /// <summary>
    /// "Deer Run  ·  Hole 5 of 18" (and "·  Ann, Bob" when more than one is playing) for the round Resume round would
    /// carry on (null = none).
    /// </summary>
    private string? ResumeText()
    {
        static string Text(string course, int hole, int holes, IEnumerable<string> players)
        {
            var names = players.ToList();
            return $"{course.Split(" (")[0]}  ·  Hole {hole} of {holes}{(names.Count > 1 ? $"  ·  {string.Join(", ", names)}" : "")}";
        }
        if (_match is { RoundComplete: false } m && _courseDef != null)
            return Text(_courseDef.Name, m.Hole.Number, m.Holes.Count, m.Players.Select(p => p.Name));
        if (_data?.LoadCurrentRound() is { Complete: false } saved && CourseLibrary.All.Any(e => e.Name == saved.Course))
        {
            int index = saved.Players[0].Current.HoleIndex;
            int hole = saved.HoleNumbers is { } numbers && index < numbers.Length ? numbers[index] : index + 1;
            return Text(saved.Course, hole, saved.Pars.Length, saved.Players.Select(p => p.Name));
        }
        return null;
    }

    /// <summary>New Round's player list was edited: it applies straight away.</summary>
    private void EditMenuPlayers(IReadOnlyList<Golfer> players)
    {
        SaveSettingsAlways(_settings with { Players = players });
        _hud.MainMenu.SetGolfers(_settings.Golfers);
        _rangePlayer %= _settings.Golfers.Count;
        ShowRangePlayer();
    }

    /// <summary>Save on a row of New Round's player list: kept as a guest (the home player is saved already).</summary>
    private void SaveMenuGuest(Golfer guest)
    {
        if (guest.Name.Equals(_settings.Home?.Name, StringComparison.OrdinalIgnoreCase)) return;
        SaveSettingsAlways(_settings.WithGuest(guest));
        _hud.MainMenu.SetSavedPlayers(_settings.SavedPlayers);
        _hud.Toast($"{guest.Name} saved as a guest", UiTheme.Accent);
    }

    /// <summary>Resume Round: the round in memory if there is one, otherwise the one saved last time.</summary>
    private async void ResumeGame()
    {
        if (_loading) return;
        bool inMemory = _match is { RoundComplete: false } && _courseDef != null;
        if (!inMemory)
        {
            var saved = _data?.LoadCurrentRound();
            int index = saved == null ? -1 : CourseLibrary.All.ToList().FindIndex(e => e.Name == saved.Course);
            if (index < 0) { _hud.Toast("No unfinished round to resume", UiTheme.Warn); return; }
            _courseIndex = index;
        }
        // The loading screen either way: the course's 3D world is built again on the way back in.
        await WithLoadingScreen(_courseIndex, () =>
        {
            if (!inMemory && !LoadCourse(resume: true)) { _hud.Toast("Couldn't load that course (see the log)", UiTheme.Danger); return; }
            _hud.ShowMainMenu(false);
            EnterCourse();
        });
    }

    /// <summary>History: the finished rounds and the saved shots, read from the data folder each time it opens.</summary>
    private void OpenHistory()
    {
        if (_data == null) { _hud.Toast("Nothing saved: the data folder couldn't be opened (see the log)", UiTheme.Warn); return; }
        _hud.History.Open(_data.LoadRounds(), History.Days(_data.LoadShots()));
    }

    /// <summary>Loads a course in the background for its stats line in the New Round list (it's kept for playing it).</summary>
    private void LoadCourseStats(int index)
    {
        var entry = CourseLibrary.All[index];
        Task.Run(() =>
        {
            string stats;
            Course? c = null;
            Dictionary<TeeColor, IReadOnlyList<Hole>>? teed = null;
            ShownCard? card = null;
            try
            {
                c = entry.Load();
                // (The holes from each set of tees, for the lengths Game Setup shows, and the scorecard's names and yardages for them.)
                teed = Enum.GetValues<TeeColor>().ToDictionary(t => t, t => TeeBoxes.Play(c, t).Holes);
                card = c.Card?.Value;
                stats = CourseSummary.Of(c).ToString();
            }
            catch (Exception ex) { stats = $"Couldn't load: {ex.Message}"; }
            Post(() =>
            {
                _hud.MainMenu.SetCourseStats(index, stats);
                if (c != null) _hud.MainMenu.SetCourseHoles(index, c.Holes, CourseAltitudeUnits(c) / Units.FeetToWorld, teed, card);
            });
        });
    }

    private CancellationTokenSource? _summaries;

    /// <summary>
    /// Reads every course's holes, par and length for the New Round grid, one course at a time in the background (each
    /// from its map alone: see <see cref="CourseLibrary.Entry.Summary"/>). Stops if the list changes or it's asked again.
    /// </summary>
    private void LoadCourseSummaries()
    {
        _summaries?.Cancel();
        var cancel = (_summaries = new CancellationTokenSource()).Token;
        var all = CourseLibrary.All;
        Task.Run(() =>
        {
            for (int i = 0; i < all.Count && !cancel.IsCancellationRequested; i++)
            {
                string stats;
                try { stats = all[i].Summary().ToString(); }
                catch (Exception ex) { stats = $"Couldn't load: {ex.Message}"; }
                int index = i;
                Post(() => { if (!cancel.IsCancellationRequested && ReferenceEquals(CourseLibrary.All, all)) _hud.MainMenu.SetCourseSummary(index, stats); });
            }
        }, cancel);
    }

    // ---- in-game menu ------------------------------------------------------------------------

    /// <summary>The in-game menu (Menu button, M, Esc with nothing else open, gamepad Start).</summary>
    private void OpenGameMenu()
    {
        if (_hud.MainMenu.IsOpen || _hud.Online.IsOpen) return;
        bool moving = _outcome != null || _player.IsPlaying;
        var items = new List<MenuItem> { new("Resume", null, "Back to the game  [Esc]", Primary: true) };
        string subtitle = "";
        if (_courseMode && _match is { } om && _online != null)
        {
            subtitle = $"Online, lobby {_online.Code}  ·  {_game.Summary(om.Players.Count)}";
            AddOnlineMenuItems(items);
        }
        else if (_practice != null)
        {
            subtitle = $"Practice  ·  green speed {_game.Stimp:0.#}";
            AddPracticeMenuItems(items, moving);
        }
        else if (_pin != null)
        {
            subtitle = $"Closest to the Pin  ·  {_pin.Setup.Summary}";
            AddPinMenuItems(items, moving);
        }
        else if (_courseMode && _match is { } m)
        {
            subtitle = _game.Summary(m.Players.Count);
            items.Add(new("Scorecard", () => _hud.ShowScorecard(true), "[S, gamepad Y]"));
            items.Add(new("Settings", OpenSettings, "Players, house rules, monitor, text size"));
            items.Add(new("Previous Hole", PreviousHole, "Everyone to the tee of the hole before", !moving));
            items.Add(new("Next Hole", NextHole, "Everyone to the next tee  [N]", !moving));
            items.Add(new("Restart Hole", RestartHole, "Everyone back to this tee  [R]", !moving));
            items.Add(new("Add / Remove Players", () => _hud.Players.Open(m.Players, _settings.SavedPlayers), "Players can join or leave part-way through", !moving));
            items.Add(new("Restart Game", ConfirmRestartGame, "A new round from the first tee", !moving));
            items.Add(new("End Game", ConfirmEndGame, "Back to the main menu"));
        }
        else
        {
            items.Add(new("Settings", OpenSettings, "Players, house rules, monitor, text size"));
            items.Add(new("Clear Session", ClearRange, "Clear the shots on the range"));
            if (_online == null)
                items.Add(new(_capture == null ? "Replay a Capture" : "Replay a Capture (on)", OpenCaptureList,
                              "Fly shots recorded beside GSPro with your physics, with GSPro's numbers beside them"));
            if (_capture != null && _captureIndex > 0) items.Add(new("Previous Captured Shot", () => PlayCapture(-1), "Fly the one before again  [Shift+N]"));
            items.Add(new("Main Menu", ShowMainMenu, "New round, resume, settings, quit"));
        }
        items.Add(new(_camera.Follow ? "Camera: Follow Ball" : "Camera: Stay Behind", ToggleCamera, "Follow the ball or stay behind it  [C]"));
        items.Add(new("Launch Monitor", _hud.ToggleDrawer, "Devices, connect / disconnect, battery, log  [L]"));
        if (_monitorLive && _session is IAlignmentMonitor) items.Add(new("Align with Stick", OpenAlignment, "Set the target line with the monitor's white stick", !moving));
        if (_online == null) items.Add(new("Physics Tuner", _tuner.Toggle, "Adjust the physics between shots, in its own window  [T]"));
        if (items.Count % 2 == 1) items.Add(new("Close", null));
        _hud.Overlay.Open(_practice != null ? _practice.Green.Name : _courseMode ? $"Hole {_match?.Hole.Number}  ·  {_courseDef?.Name}" : "Driving range", subtitle, items, columns: 2);
    }

    private void ConfirmRestartGame()
    {
        if (_outcome != null) return;
        _hud.Overlay.Open("Restart the game?", "Everyone goes back to the first tee and this round's scores are dropped. Players and house rules come from the settings; the game and conditions stay as they are.",
            new MenuItem[] { new("Restart Game", NewRound, Primary: true), new("Cancel", null) });
    }

    private void ConfirmEndGame()
    {
        bool done = _match?.RoundComplete ?? true;
        _hud.Overlay.Open("End the game?",
            done ? "The round is finished and saved with your scorecards." : "Keep the round to carry on later with Resume Round on the main menu, or throw it away.",
            done ? new MenuItem[] { new("Main Menu", ShowMainMenu, Primary: true), new("Cancel", null) }
                 : new MenuItem[] { new("Keep It and Go to Menu", ShowMainMenu, Primary: true), new("Discard the Round", DiscardRound), new("Cancel", null) });
    }

    /// <summary>End Game without keeping the round.</summary>
    private void DiscardRound()
    {
        if (_outcome != null) FinishShot();
        _match = null;
        _data?.ClearCurrentRound();
        if (_courseMode) EnterRange();
        ShowMainMenu();
    }
}
