using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Audio;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Screens.Blitz;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;
using MegaCrit.Sts2.Core.Nodes.Screens.CustomRun;
using MegaCrit.Sts2.Core.Nodes.Screens.Dread;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

namespace QuickPlayAgainButton.QuickPlayAgainButtonCode;

/// <summary>
/// Leaves the finished run, either for a new one or for the selection screen of the same game mode.
/// A quick start goes straight into the new run. Rotating Dread runs never quick start, because the
/// next character and the win streak are worked out by the Dread screen.
/// </summary>
internal static class Rematch
{
    private const double ReadyTimeoutSeconds = 15;

    private static bool _inProgress;

    public static async Task RunAsync(RunState runState, Player localPlayer, bool quickStart)
    {
        if (_inProgress)
        {
            return;
        }

        _inProgress = true;
        try
        {
            // Read everything off the run before leaving it; returning to the menu cleans it up.
            var characterId = localPlayer.Character.Id;
            var rotating = localPlayer.ExtraFields.IsPlayingRotatingCharacter;
            var ascension = runState.AscensionLevel;
            var gameMode = runState.GameMode;
            var isCustomGame = runState.IsCustomGame;
            // Fresh copies, as the finished run's modifiers may carry state from it.
            var modifiers = runState.Modifiers
                .Select(m => ModifierModel.FromSerializable(m.ToSerializable()))
                .ToList();

            if (quickStart)
            {
                var netId = localPlayer.NetId;
                await StartDirectlyAsync(characterId, netId, gameMode, isCustomGame, ascension, modifiers);
                return;
            }

            await NGame.Instance!.ReturnToMainMenuAfterRun();

            var mainMenu = NGame.Instance.MainMenu;
            if (mainMenu == null)
            {
                MainFile.Logger.Info("Play Again: main menu was not available");
                return;
            }

            // Open the singleplayer submenu first so Back behaves as if the player navigated here.
            mainMenu.OpenSingleplayerSubmenu();

            if (isCustomGame)
            {
                await OpenCustomAsync(mainMenu, characterId, gameMode, ascension, modifiers);
            }
            else if (gameMode == GameMode.Dread)
            {
                await OpenDreadAsync(mainMenu, characterId, rotating);
            }
            else if (gameMode == GameMode.Blitz)
            {
                var screen = mainMenu.SubmenuStack.GetSubmenuType<NBlitzScreen>();
                screen.InitializeSingleplayer();
                mainMenu.SubmenuStack.Push(screen);
                await SetUpAsync(screen, "_embarkButton", characterId, ascension);
            }
            else
            {
                var screen = mainMenu.SubmenuStack.GetSubmenuType<NCharacterSelectScreen>();
                screen.InitializeSingleplayer();
                mainMenu.SubmenuStack.Push(screen);
                await SetUpAsync(screen, "_embarkButton", characterId, ascension);
            }
        }
        catch (Exception ex)
        {
            MainFile.Logger.Info($"Play Again failed: {ex}");
        }
        finally
        {
            _inProgress = false;
        }
    }

    // The same steps the selection screens take once their start button is pressed.
    private static async Task StartDirectlyAsync(
        ModelId characterId,
        ulong netId,
        GameMode gameMode,
        bool isCustomGame,
        int ascension,
        List<ModifierModel> modifiers)
    {
        var character = ModelDb.GetById<CharacterModel>(characterId);
        var unlockState = SaveManager.Instance.GenerateUnlockStateFromProgress();
        var seed = SeedHelper.GetRandomSeed();
        var rng = new Rng(StringHelper.GetDeterministicHashCode(seed), "act_selection");
        var acts = ActModel.GetRandomList(rng, unlockState, isMultiplayer: false).ToList();
        var player = Player.CreateForNewRun(character, unlockState, netId);

        NAudioManager.Instance?.StopMusic();
        SfxCmd.Play(character.CharacterTransitionSfx);
        await NGame.Instance!.Transition.FadeOut(0.8f, character.CharacterSelectTransitionPath);

        try
        {
            RunManager.Instance.CleanUp();

            MainFile.Logger.Info(
                $"Starting new run with {character.Id.Entry} at ascension {ascension} (seed: {seed})");

            await NGame.Instance.StartNewSingleplayerRun(
                player,
                shouldSave: true,
                acts,
                modifiers,
                seed,
                gameMode,
                isCustomGame,
                ascension);
        }
        catch (Exception ex)
        {
            // The finished run is gone by now, so don't leave the player on a black screen.
            MainFile.Logger.Info($"Play Again failed: {ex}");
            await NGame.Instance.ReturnToMainMenuWithInternalError(ex);
        }
    }

    private static async Task OpenCustomAsync(
        NMainMenu mainMenu,
        ModelId characterId,
        GameMode gameMode,
        int ascension,
        IReadOnlyList<ModifierModel> modifiers)
    {
        var screen = mainMenu.SubmenuStack.GetSubmenuType<NCustomRunScreen>();
        screen.InitializeSingleplayer();
        mainMenu.SubmenuStack.Push(screen);

        // Game mode goes first, since changing it resets the ascension.
        Reflect.Get<NCustomGameModeDropdown>(screen, "_gameModeDropdown")?.SetSelectedGameMode(gameMode);
        Reflect.Get<NCustomRunModifiersList>(screen, "_modifiersList")?.SetTickedModifiers(modifiers);
        await SetUpAsync(screen, "_confirmButton", characterId, ascension);
    }

    private static async Task SetUpAsync(
        Control screen,
        string startButtonField,
        ModelId characterId,
        int ascension)
    {
        // Waits out the character unlock animation, which picks the new character when it ends.
        var startButton = Reflect.Get<NClickableControl>(screen, startButtonField);
        if (startButton == null || !await WaitUntilReadyAsync(screen, startButton))
        {
            return;
        }

        if (!SelectCharacter(screen, characterId))
        {
            return;
        }

        // Selecting a character applies its saved ascension, so restore the run's afterwards.
        var lobby = Reflect.Get<StartRunLobby>(screen, "_lobby");
        if (lobby != null)
        {
            Reflect.Get<NAscensionPanel>(screen, "_ascensionPanel")?
                .SetAscensionLevel(Math.Min(ascension, lobby.MaxAscension));
        }
    }

    private static async Task OpenDreadAsync(
        NMainMenu mainMenu,
        ModelId characterId,
        bool rotating)
    {
        var screen = mainMenu.SubmenuStack.GetSubmenuType<NDreadScreen>();
        screen.InitializeSingleplayer();
        mainMenu.SubmenuStack.Push(screen);

        var startButton = Reflect.Get<NClickableControl>(screen, "_embarkButton");
        if (startButton == null || !await WaitUntilReadyAsync(screen, startButton))
        {
            return;
        }

        if (rotating)
        {
            // The screen's own preference follows the rotation, including a broken streak. It only
            // selects it by itself for mouse users, so do the same for controller users.
            var preferred = AccessTools.Property(typeof(NDreadScreen), "InitialFocusedControl")
                .GetValue(screen) as NCharacterSelectButton;
            preferred?.Select();
        }
        else
        {
            SelectCharacter(screen, characterId);
        }
    }

    private static bool SelectCharacter(Control screen, ModelId characterId)
    {
        var button = Reflect.Get<Control>(screen, "_charButtonContainer")?
            .GetChildren()
            .OfType<NCharacterSelectButton>()
            .FirstOrDefault(b => !b.IsRandom && !b.IsLocked && b.Character.Id == characterId);
        button?.Select();
        return button != null;
    }

    private static async Task<bool> WaitUntilReadyAsync(Control screen, NClickableControl startButton)
    {
        var tree = screen.GetTree();
        var deadline = Time.GetTicksMsec() + (ulong)(ReadyTimeoutSeconds * 1000);

        // The screens finish opening, and start their animations, over the first few frames.
        for (var frame = 0; Time.GetTicksMsec() < deadline; frame++)
        {
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            if (!GodotObject.IsInstanceValid(screen) || !screen.IsVisibleInTree())
            {
                return false;
            }

            if (frame >= 3 && startButton.IsEnabled && !Reflect.Get<bool>(screen, "_doingChainAnimation"))
            {
                return true;
            }
        }

        MainFile.Logger.Info("Play Again: the selection screen did not become ready");
        return false;
    }
}
