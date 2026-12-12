using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;

[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
public sealed class DirectionalScuttlebracePlugin : BaseUnityPlugin
{
    public const string PluginGuid = "io.epeon.directionalscuttlebrace";
    public const string PluginName = "Directional Scuttlebrace";
    public const string PluginVersion = "1.0.0";

    private Harmony _harmony;

    private void Awake()
    {
        var heroControllerType = AccessTools.TypeByName("HeroController");
        if (heroControllerType == null)
        {
            Logger.LogError("Could not find HeroController. This game build may have changed.");
            return;
        }

        var target = AccessTools.Method(heroControllerType, "HeroDashPressed");
        if (target == null)
        {
            Logger.LogError("Could not find HeroController.HeroDashPressed. No patch was installed.");
            return;
        }

        // Resolve every game member the patch touches once, here, so pressing
        // dash never has to look anything up by name.
        string missing = DirectionalScuttlePatch.Initialize(heroControllerType, Logger);
        if (missing != null)
        {
            Logger.LogError("Could not find " + missing + ". This game build may have changed; no patch was installed.");
            return;
        }

        _harmony = new Harmony(PluginGuid);

        try
        {
            var patchType = typeof(DirectionalScuttlePatch);
            _harmony.Patch(
                target,
                prefix: new HarmonyMethod(AccessTools.Method(patchType, nameof(DirectionalScuttlePatch.Prefix))),
                postfix: new HarmonyMethod(AccessTools.Method(patchType, nameof(DirectionalScuttlePatch.Postfix))),
                transpiler: new HarmonyMethod(AccessTools.Method(patchType, nameof(DirectionalScuttlePatch.Transpiler))));

            Logger.LogInfo("Directional Scuttlebrace loaded. Hold Left/Right + Down + Sprint to choose the scuttle direction.");
        }
        catch (Exception ex)
        {
            Logger.LogError("Failed to patch HeroController.HeroDashPressed. The game will keep vanilla behaviour. " + ex);
        }
    }
}

internal static class DirectionalScuttlePatch
{
    private static ManualLogSource _logger;
    private static bool _directionalOverride;
    private static bool _warnedOnce;

    // Cached at load time by Initialize.
    private static FieldInfo _inputHandlerField;   // HeroController.inputHandler
    private static FieldInfo _inputActionsField;   // InputHandler.inputActions
    private static FieldInfo _downField;           // HeroActions.Down
    private static FieldInfo _leftField;           // HeroActions.Left
    private static FieldInfo _rightField;          // HeroActions.Right
    private static MethodInfo _isPressedGetter;    // OneAxisInputControl.IsPressed
    private static MethodInfo _faceLeft;           // HeroController.FaceLeft
    private static MethodInfo _faceRight;          // HeroController.FaceRight
    private static MethodInfo _scuttleToolGetter;  // GlobalSettings.Gameplay.ScuttleCharmTool (static)
    private static MethodInfo _isEquippedGetter;   // ToolBase.IsEquipped

    // Returns null on success, or the name of the first member that could not be found.
    public static string Initialize(Type heroControllerType, ManualLogSource logger)
    {
        _logger = logger;

        _inputHandlerField = AccessTools.Field(heroControllerType, "inputHandler");
        if (_inputHandlerField == null) return "HeroController.inputHandler";

        _inputActionsField = AccessTools.Field(_inputHandlerField.FieldType, "inputActions");
        if (_inputActionsField == null) return "InputHandler.inputActions";

        Type actionsType = _inputActionsField.FieldType;
        _downField = AccessTools.Field(actionsType, "Down");
        _leftField = AccessTools.Field(actionsType, "Left");
        _rightField = AccessTools.Field(actionsType, "Right");
        if (_downField == null || _leftField == null || _rightField == null) return "HeroActions.Down/Left/Right";

        _isPressedGetter = AccessTools.PropertyGetter(_downField.FieldType, "IsPressed");
        if (_isPressedGetter == null) return "IsPressed on " + _downField.FieldType.Name;

        _faceLeft = AccessTools.Method(heroControllerType, "FaceLeft", Type.EmptyTypes);
        _faceRight = AccessTools.Method(heroControllerType, "FaceRight", Type.EmptyTypes);
        if (_faceLeft == null || _faceRight == null) return "HeroController.FaceLeft/FaceRight";

        // Look the type up directly in the game's assembly: a fast, exact lookup,
        // unlike AccessTools.TypeByName, which scans every loaded type.
        Type gameplayType = heroControllerType.Assembly.GetType("GlobalSettings.Gameplay");
        if (gameplayType == null) return "GlobalSettings.Gameplay";

        _scuttleToolGetter = AccessTools.PropertyGetter(gameplayType, "ScuttleCharmTool");
        if (_scuttleToolGetter == null || !_scuttleToolGetter.IsStatic) return "GlobalSettings.Gameplay.ScuttleCharmTool";

        _isEquippedGetter = AccessTools.PropertyGetter(_scuttleToolGetter.ReturnType, "IsEquipped");
        if (_isEquippedGetter == null) return "IsEquipped on " + _scuttleToolGetter.ReturnType.Name;

        return null;
    }

    // Runs before the vanilla Scuttlebrace check. Scuttlebrace propels Hornet
    // backwards relative to her facing, so face opposite the requested travel direction.
    public static void Prefix(object __instance)
    {
        _directionalOverride = false;

        try
        {
            object inputHandler = _inputHandlerField.GetValue(__instance);
            if (inputHandler == null)
                return;

            object inputActions = _inputActionsField.GetValue(inputHandler);
            if (inputActions == null)
                return;

            if (!IsPressed(_downField.GetValue(inputActions)) || !IsScuttlebraceEquipped())
                return;

            bool left = IsPressed(_leftField.GetValue(inputActions));
            bool right = IsPressed(_rightField.GetValue(inputActions));

            // Exactly one horizontal direction must be held. With neither held,
            // vanilla direction behaviour remains unchanged. With both held, the
            // original game input handling is preserved.
            if (left == right)
                return;

            // Travel left => face right (and vice versa), because the scuttle goes backwards.
            (left ? _faceRight : _faceLeft).Invoke(__instance, null);
            _directionalOverride = true;
        }
        catch (Exception ex)
        {
            _directionalOverride = false;

            // Warn once rather than on every dash press.
            if (!_warnedOnce)
            {
                _warnedOnce = true;
                _logger?.LogWarning("Could not read Scuttlebrace input; using vanilla behaviour. " + ex);
            }
        }
    }

    public static void Postfix()
    {
        _directionalOverride = false;
    }

    // In HeroDashPressed, vanilla sends Left/Right presses to the ordinary dash
    // path instead of the SCUTTLE event. When the Prefix has selected a direction,
    // make only those two guard reads appear false so the original Scuttlebrace
    // activation path continues untouched.
    public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        MethodInfo helper = AccessTools.Method(typeof(DirectionalScuttlePatch), nameof(HorizontalGuardIsPressed));
        int replacements = 0;

        for (int i = 1; i < code.Count; i++)
        {
            if (code[i].opcode != OpCodes.Callvirt || !(code[i].operand is MethodInfo called) || called.Name != "get_IsPressed")
                continue;

            CodeInstruction previous = code[i - 1];
            if (previous.opcode != OpCodes.Ldfld || !(previous.operand is FieldInfo field))
                continue;

            if (field.Name != "Left" && field.Name != "Right")
                continue;

            // Replace instance getter call with a static object -> bool helper.
            // The OneAxisInputControl instance already on the IL stack is an object reference.
            code[i].opcode = OpCodes.Call;
            code[i].operand = helper;
            replacements++;
        }

        if (replacements != 2)
        {
            throw new InvalidOperationException(
                "Expected to patch the Left and Right input checks in HeroDashPressed, but found " + replacements + ". " +
                "This Assembly-CSharp build may have changed; refusing to install a partial patch.");
        }

        return code;
    }

    public static bool HorizontalGuardIsPressed(object inputControl)
    {
        if (_directionalOverride)
            return false;

        return IsPressed(inputControl);
    }

    private static bool IsScuttlebraceEquipped()
    {
        object tool = _scuttleToolGetter.Invoke(null, null);
        return tool != null && (bool)_isEquippedGetter.Invoke(tool, null);
    }

    private static bool IsPressed(object inputControl)
    {
        return inputControl != null && (bool)_isPressedGetter.Invoke(inputControl, null);
    }
}
