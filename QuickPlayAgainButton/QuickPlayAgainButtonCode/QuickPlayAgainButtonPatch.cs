using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Screens.GameOverScreen;
using MegaCrit.Sts2.Core.Runs;

namespace QuickPlayAgainButton.QuickPlayAgainButtonCode;

/// <summary>
/// Adds "Play Again" to the game over screen, with "Character Select" revealed above it on hover
/// or controller focus. After a rotating Dread run there is only "Play Again", which goes to the
/// Dread screen.
/// </summary>
[HarmonyPatch]
public static class QuickPlayAgainButtonPatch
{
    private const string PlayAgainName = "PlayAgainButton";
    private const string CharacterSelectName = "CharacterSelectButton";
    private const float HorizontalOffset = 320f;

    // How long Character Select takes to fade in or out.
    private const double FadeSeconds = 0.3;

    // Gap between the stacked buttons, as a fraction of the button height.
    private const float StackGap = 0.5f;

    // How much a hovered button grows past its rest size on each side.
    private static readonly Vector2 HoverMargin = new(13f, 3f);

    // Exclude DuplicateFlags.Signals so we don't inherit the main menu button's click handler.
    private const int DuplicateWithoutSignals = (int)(
        Node.DuplicateFlags.Groups |
        Node.DuplicateFlags.Scripts |
        Node.DuplicateFlags.UseInstantiation);

    private static readonly MethodInfo UnregisterHotkeysMethod =
        AccessTools.Method(typeof(NButton), "UnregisterHotkeys");

    private static readonly MethodInfo UnfocusMethod =
        AccessTools.Method(typeof(NReturnToMainMenuButton), "OnUnfocus");

    private static readonly PropertyInfo IsFocusedProperty =
        AccessTools.Property(typeof(NClickableControl), "IsFocused");

    private static ButtonStack? _stack;

    private sealed class ButtonStack
    {
        public required NReturnToMainMenuButton PlayAgain { get; init; }
        public required NReturnToMainMenuButton CharacterSelect { get; init; }

        // Both buttons and the gap between them, in the parent's coordinates.
        public required Rect2 HoverArea { get; init; }

        // False after a rotating Dread run, where Play Again itself goes to the selection screen.
        public bool OffersCharacterSelect { get; set; }

        // The button currently drawn as hovered.
        public NReturnToMainMenuButton? Highlighted { get; set; }
        public bool Releasing { get; set; }

        // Set while Character Select is fading out. It stays enabled, and so reachable, until then.
        public Tween? FadeOut { get; set; }

        public bool Contains(NReturnToMainMenuButton button) =>
            button == PlayAgain || button == CharacterSelect;

        public bool IsMouseInside()
        {
            return NControllerManager.Instance?.IsUsingDirectionalNavigation != true
                && CharacterSelect.IsEnabled
                && HoverArea.HasPoint(PlayAgain.GetParent<Control>().GetLocalMousePosition());
        }
    }

    [HarmonyPatch(typeof(NGameOverScreen), "_Ready")]
    public static class GameOverReadyPatch
    {
        [HarmonyPostfix]
        private static void AddButtons(
            NGameOverScreen __instance,
            NReturnToMainMenuButton ____mainMenuButton,
            Control ____uiNode)
        {
            AddButtonStack(__instance, ____mainMenuButton, ____uiNode);
        }
    }

    [HarmonyPatch(typeof(NReturnToMainMenuButton), "OnEnable")]
    public static class ButtonEnabledPatch
    {
        [HarmonyPostfix]
        private static void SyncButtons(NReturnToMainMenuButton __instance)
        {
            if (__instance.Name == PlayAgainName || __instance.Name == CharacterSelectName)
            {
                // Ours must not take MegaInput.select — NHotkeyManager only fires the last
                // registered binding, which would steal confirm from Main Menu.
                UnregisterHotkeysMethod.Invoke(__instance, null);
                return;
            }

            var screen = FindGameOverScreen(__instance);
            if (screen != null && __instance == screen.GetNode<NReturnToMainMenuButton>("%MainMenuButton"))
            {
                ShowPlayAgain(screen, __instance);
            }
        }
    }

    // Moving between the two buttons crosses empty space; keep the hover look while there.
    [HarmonyPatch(typeof(NReturnToMainMenuButton), "OnUnfocus")]
    public static class ButtonUnfocusPatch
    {
        [HarmonyPrefix]
        private static bool HoldHover(NReturnToMainMenuButton __instance)
        {
            return _stack is not { Releasing: false } stack
                || !GodotObject.IsInstanceValid(stack.PlayAgain)
                || !stack.Contains(__instance)
                || !__instance.IsEnabled
                || !stack.IsMouseInside();
        }
    }

    [HarmonyPatch(typeof(NGameOverScreen), "OnMainMenuButtonPressed")]
    public static class MainMenuPressedPatch
    {
        [HarmonyPostfix]
        private static void DisableButtons()
        {
            DisableStack();
        }
    }

    private static void AddButtonStack(
        NGameOverScreen screen,
        NReturnToMainMenuButton mainMenuButton,
        Control uiNode)
    {
        var center = Reflect.Get<Vector2>(mainMenuButton, "_showPosition");
        var halfOffset = new Vector2(HorizontalOffset * 0.5f, 0f);

        var playAgain = CreateButton(mainMenuButton, uiNode, PlayAgainName, Labels.PlayAgain);
        var characterSelect = CreateButton(mainMenuButton, uiNode, CharacterSelectName, Labels.CharacterSelect);

        var playAgainPosition = center - halfOffset;
        var height = playAgain.Size.Y;
        var characterSelectPosition = playAgainPosition - new Vector2(0f, height * (1f + StackGap));

        SetShowPosition(mainMenuButton, center + halfOffset);
        SetShowPosition(playAgain, playAgainPosition);
        SetShowPosition(characterSelect, characterSelectPosition);

        playAgain.Released += _ => Start(screen, quickStart: true);
        characterSelect.Released += _ => Start(screen, quickStart: false);

        var area = new Rect2(
            characterSelectPosition,
            new Vector2(playAgain.Size.X, playAgainPosition.Y + height - characterSelectPosition.Y));

        _stack = new ButtonStack
        {
            PlayAgain = playAgain,
            CharacterSelect = characterSelect,
            HoverArea = area.GrowIndividual(HoverMargin.X, HoverMargin.Y, HoverMargin.X, HoverMargin.Y),
        };
        TaskHelper.RunSafely(TrackHoverAsync(_stack));

        MainFile.Logger.Info("Added Play again buttons to game over screen");
    }

    private static NReturnToMainMenuButton CreateButton(
        NReturnToMainMenuButton template,
        Control uiNode,
        string name,
        string label)
    {
        var button = (NReturnToMainMenuButton)template.Duplicate(DuplicateWithoutSignals);
        button.Name = name;

        var image = button.GetNode<TextureRect>("Image");
        image.Material = (ShaderMaterial)image.Material.Duplicate();
        Reflect.Set(button, "_hsv", image.Material);

        uiNode.AddChild(button);
        uiNode.MoveChild(button, template.GetIndex());

        button.GetNode<MegaLabel>("Label").SetTextAutoSize(label);
        button.Disable();
        UnregisterHotkeysMethod.Invoke(button, null);
        return button;
    }

    private static void SetShowPosition(NReturnToMainMenuButton button, Vector2 showPosition)
    {
        Reflect.Set(button, "_showPosition", showPosition);
        button.Position = showPosition;
    }

    // Reveals Character Select while either button, or the gap between them, is hovered or focused.
    private static async Task TrackHoverAsync(ButtonStack stack)
    {
        var (playAgain, characterSelect) = (stack.PlayAgain, stack.CharacterSelect);
        var tree = playAgain.GetTree();

        while (true)
        {
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            if (!GodotObject.IsInstanceValid(playAgain) || !GodotObject.IsInstanceValid(characterSelect))
            {
                return;
            }

            var focused = IsFocused(playAgain) ? playAgain
                : IsFocused(characterSelect) ? characterSelect
                : null;
            var mouseInside = stack.IsMouseInside();

            if (stack.Highlighted is { } previous && previous != focused && (focused != null || !mouseInside))
            {
                if (!IsFocused(previous))
                {
                    stack.Releasing = true;
                    UnfocusMethod.Invoke(previous, null);
                    stack.Releasing = false;
                }

                stack.Highlighted = null;
            }

            stack.Highlighted = focused ?? stack.Highlighted;

            if (!playAgain.IsEnabled || !stack.OffersCharacterSelect)
            {
                HideCharacterSelect(stack);
            }
            else if (focused != null || mouseInside)
            {
                ShowCharacterSelect(stack);
            }
            else if (characterSelect.IsEnabled && stack.FadeOut == null)
            {
                FadeOutCharacterSelect(stack);
            }
        }
    }

    private static void ShowCharacterSelect(ButtonStack stack)
    {
        var button = stack.CharacterSelect;
        if (button.IsEnabled && stack.FadeOut == null)
        {
            return;
        }

        stack.FadeOut?.Kill();
        stack.FadeOut = null;
        var wasHidden = !button.IsEnabled;
        button.Enable();

        // Replace the game's own, slower fade. Coming back part way through a fade-out
        // continues from the current opacity.
        Reflect.Get<Tween>(button, "_tween")?.Kill();
        if (wasHidden)
        {
            button.Modulate = StsColors.transparentBlack;
        }

        var fadeIn = button.CreateTween();
        fadeIn.TweenProperty(button, "modulate", Colors.White, FadeSeconds);
        Reflect.Set(button, "_tween", fadeIn);
    }

    private static void FadeOutCharacterSelect(ButtonStack stack)
    {
        var button = stack.CharacterSelect;
        Reflect.Get<Tween>(button, "_tween")?.Kill();
        stack.FadeOut = button.CreateTween();
        stack.FadeOut.TweenProperty(button, "modulate", StsColors.transparentBlack, FadeSeconds);
        stack.FadeOut.TweenCallback(Callable.From(() => HideCharacterSelect(stack)));
    }

    private static void HideCharacterSelect(ButtonStack stack)
    {
        stack.FadeOut?.Kill();
        stack.FadeOut = null;
        stack.CharacterSelect.Disable();
    }

    private static bool IsFocused(NClickableControl button) =>
        (bool)IsFocusedProperty.GetValue(button)!;

    private static void ShowPlayAgain(NGameOverScreen screen, NReturnToMainMenuButton mainMenuButton)
    {
        if (_stack is not { } stack || !GodotObject.IsInstanceValid(stack.PlayAgain))
        {
            return;
        }

        var runState = Reflect.Get<RunState>(screen, "_runState");
        if (runState == null || !IsEligible(runState))
        {
            DisableStack();
            return;
        }

        var (playAgain, characterSelect) = (stack.PlayAgain, stack.CharacterSelect);
        stack.OffersCharacterSelect = !IsRotatingDread(screen, runState);
        playAgain.Enable();
        playAgain.FocusNeighborRight = mainMenuButton.GetPath();
        playAgain.FocusNeighborTop = stack.OffersCharacterSelect ? characterSelect.GetPath() : playAgain.GetPath();
        characterSelect.FocusNeighborBottom = playAgain.GetPath();
        characterSelect.FocusNeighborRight = mainMenuButton.GetPath();
        mainMenuButton.FocusNeighborLeft = playAgain.GetPath();
    }

    private static void DisableStack()
    {
        if (_stack is { } stack && GodotObject.IsInstanceValid(stack.PlayAgain))
        {
            stack.PlayAgain.Disable();
            HideCharacterSelect(stack);
        }
    }

    private static void Start(NGameOverScreen screen, bool quickStart)
    {
        var runState = Reflect.Get<RunState>(screen, "_runState");
        var localPlayer = Reflect.Get<Player>(screen, "_localPlayer");
        if (runState == null || localPlayer == null || !IsEligible(runState))
        {
            MainFile.Logger.Info("Play Again clicked but the run is not eligible or was missing");
            return;
        }

        quickStart &= !IsRotatingDread(screen, runState);
        MainFile.Logger.Info(quickStart ? "Play Again clicked" : "Character Select clicked");
        DisableStack();
        screen.GetNode<NReturnToMainMenuButton>("%MainMenuButton").Disable();
        TaskHelper.RunSafely(Rematch.RunAsync(runState, localPlayer, quickStart));
    }

    private static bool IsRotatingDread(NGameOverScreen screen, RunState runState)
    {
        return runState.GameMode == GameMode.Dread
            && !runState.IsCustomGame
            && Reflect.Get<Player>(screen, "_localPlayer")?.ExtraFields.IsPlayingRotatingCharacter == true;
    }

    private static bool IsEligible(RunState runState)
    {
        return RunManager.Instance.NetService.Type == NetGameType.Singleplayer
            && runState.GameMode != GameMode.Daily;
    }

    private static NGameOverScreen? FindGameOverScreen(Node node)
    {
        var current = node;
        while (current != null)
        {
            if (current is NGameOverScreen screen)
            {
                return screen;
            }

            current = current.GetParent();
        }

        return null;
    }
}
