using System;
using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>
/// One-shot EDITOR helper that builds the level system's scene objects in SampleScene
/// (Levels + LevelManager, Level Content, Level Select / Level Complete pages, objective HUD)
/// and adds the Wall component to the Thimble prefab. Everything it creates is saved into the
/// scene/prefab like hand-made objects; nothing is created at runtime. Safe to delete afterwards.
/// </summary>
public static class LevelSystemSetup
{
    private const string PrefabFolder = "Assets/Prefabs/";
    private const string ThimblePath = PrefabFolder + "Thimble.prefab";

    private const string Regular = "Button.prefab";
    private const string Shield = "Button_blue.prefab";
    private const string Dynamite = "Button_dynamite.prefab";
    private const string Gold = "Button_gold.prefab";
    private const string Dodger = "Button_green.prefab";
    private const string Heart = "Button_pink.prefab";
    private const string Strike = "Button_purple.prefab";
    private const string Attacker = "Button_red.prefab";
    private static readonly string[] AllButtons = { Regular, Shield, Attacker, Dynamite, Gold, Dodger, Heart, Strike };

    private sealed class LevelDef
    {
        public string ObjectName;
        public Type Type;
        public string DisplayName;
        public string Description;
        public string[] Pool;
        public bool Obstacles;
        public int EasyButtons;
        public int HardButtons;
        public float Ramp;
        public float MaxScroll;
        public Vector2 Gravity;
        public float EasyWallGap = 3.8f;
        public float HardWallGap = 1.35f;
        public Action<SerializedObject> Objective;
    }

    private static readonly LevelDef[] Levels =
    {
        new LevelDef
        {
            ObjectName = "L1_Basics", Type = typeof(ScoreTargetLevel), DisplayName = "Basics",
            Description = "Circle the buttons. Reach 150 points.",
            Pool = new[] { Regular }, Obstacles = false,
            EasyButtons = 2, HardButtons = 4, Ramp = 60f, MaxScroll = 2f, Gravity = new Vector2(0.5f, 0.9f),
            Objective = so => Prop(so, "targetScore").intValue = 150,
        },
        new LevelDef
        {
            ObjectName = "L2_ShieldsStrikes", Type = typeof(ScoreTargetLevel), DisplayName = "Shields & Strikes",
            Description = "Shielded and strike buttons join in. Reach 400 points.",
            Pool = new[] { Regular, Shield, Strike, Heart }, Obstacles = false,
            EasyButtons = 2, HardButtons = 6, Ramp = 90f, MaxScroll = 3f, Gravity = new Vector2(0.6f, 1.1f),
            Objective = so => Prop(so, "targetScore").intValue = 400,
        },
        new LevelDef
        {
            ObjectName = "L3_Danger", Type = typeof(SurvivalLevel), DisplayName = "Danger Zone",
            Description = "Dynamite, dodgers, attackers and thimbles. Survive 90 seconds.",
            Pool = new[] { Regular, Dynamite, Dodger, Attacker, Heart }, Obstacles = true,
            EasyButtons = 3, HardButtons = 7, Ramp = 90f, MaxScroll = 4f, Gravity = new Vector2(0.7f, 1.3f),
            EasyWallGap = 3.8f, HardWallGap = 2f,
            Objective = so => Prop(so, "surviveSeconds").floatValue = 90f,
        },
        new LevelDef
        {
            ObjectName = "L4_Rush", Type = typeof(RushLevel), DisplayName = "Rush",
            Description = "Everything, fast. 600 points in 75 seconds.",
            Pool = AllButtons, Obstacles = true,
            EasyButtons = 5, HardButtons = 11, Ramp = 60f, MaxScroll = 6f, Gravity = new Vector2(0.9f, 1.6f),
            Objective = so =>
            {
                Prop(so, "targetScore").intValue = 600;
                Prop(so, "timeLimit").floatValue = 75f;
            },
        },
        new LevelDef
        {
            ObjectName = "L5_Endless", Type = typeof(EndlessLevel), DisplayName = "Endless",
            Description = "The original endless mode. Go for a high score.",
            Pool = AllButtons, Obstacles = true,
            EasyButtons = 1, HardButtons = 11, Ramp = 400f, MaxScroll = 6f, Gravity = new Vector2(0.5f, 1.5f),
        },
    };

    [MenuItem("Tools/Level System/Build Scene Objects")]
    private static void Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogError("Exit Play Mode before building the level system.");
            return;
        }

        GameUIController ui = Object.FindAnyObjectByType<GameUIController>(FindObjectsInactive.Include);
        NeedleManager needle = Object.FindAnyObjectByType<NeedleManager>(FindObjectsInactive.Include);
        ButtonManager buttons = needle != null ? needle.GetComponent<ButtonManager>() : null;
        Camera cam = Camera.main != null ? Camera.main : Object.FindAnyObjectByType<Camera>();
        if (ui == null || needle == null || buttons == null || cam == null)
        {
            Debug.LogError("Open SampleScene first: GameUIController, NeedleManager, ButtonManager and a Camera are required.");
            return;
        }

        if (Object.FindAnyObjectByType<LevelManager>(FindObjectsInactive.Include) != null)
        {
            Debug.LogError("A LevelManager already exists in this scene. Delete 'Levels', 'Level Content', " +
                           "the LevelSelect/LevelComplete pages and 'ObjectiveText' to rebuild.");
            return;
        }

        SerializedObject uiSo = new SerializedObject(ui);
        GameObject deathPage = Prop(uiSo, "deathPage").objectReferenceValue as GameObject;
        if (deathPage == null)
        {
            Debug.LogError("GameUIController has no Death page assigned; it is used as the template for the new pages.");
            return;
        }

        GameObject thimble = AssetDatabase.LoadAssetAtPath<GameObject>(ThimblePath);
        if (thimble == null)
        {
            Debug.LogError($"Could not find obstacle prefab at {ThimblePath}.");
            return;
        }

        Undo.SetCurrentGroupName("Build Level System");
        int undoGroup = Undo.GetCurrentGroup();

        RemoveMissingScripts();
        EnsureWallOnPrefab(ThimblePath);

        // Scene roots.
        GameObject contentRoot = new GameObject("Level Content");
        Undo.RegisterCreatedObjectUndo(contentRoot, "Create Level Content");

        GameObject levelsRoot = new GameObject("Levels");
        Undo.RegisterCreatedObjectUndo(levelsRoot, "Create Levels");
        LevelManager levelManager = Undo.AddComponent<LevelManager>(levelsRoot);

        List<Level> levels = new List<Level>();
        foreach (LevelDef def in Levels)
        {
            levels.Add(CreateLevel(def, levelsRoot.transform, needle, buttons, cam, contentRoot.transform, thimble));
        }

        SerializedObject managerSo = new SerializedObject(levelManager);
        SetObjectArray(Prop(managerSo, "levels"), levels.ToArray());
        managerSo.ApplyModifiedPropertiesWithoutUndo();

        // UI.
        Transform pages = deathPage.transform.parent;
        GameObject levelSelectPage = BuildLevelSelectPage(deathPage, pages, ui, levelManager, levels);
        GameObject levelCompletePage = BuildLevelCompletePage(deathPage, pages, ui,
            out TMP_Text completeScoreText, out GameObject nextButton);
        AddLevelSelectButtonToDeathPage(deathPage, ui);
        RewirePauseTutorialButton(uiSo, ui);
        TMP_Text objectiveText = BuildObjectiveText(deathPage, pages.parent);

        Prop(uiSo, "levelManager").objectReferenceValue = levelManager;
        Prop(uiSo, "levelSelectPage").objectReferenceValue = levelSelectPage;
        Prop(uiSo, "levelCompletePage").objectReferenceValue = levelCompletePage;
        Prop(uiSo, "levelCompleteScoreText").objectReferenceValue = completeScoreText;
        Prop(uiSo, "nextLevelButton").objectReferenceValue = nextButton;
        Prop(uiSo, "objectiveText").objectReferenceValue = objectiveText;
        uiSo.ApplyModifiedProperties();

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(ui.gameObject.scene);
        Selection.activeGameObject = levelsRoot;
        Debug.Log("Level system built. Review the new objects, adjust the UI layout, then save the scene (Ctrl+S).");
    }

    [MenuItem("Tools/Level System/Pause Menu: Tutorial Button -> Level Select")]
    private static void RewirePauseTutorialButtonMenu()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogError("Exit Play Mode first.");
            return;
        }

        GameUIController ui = Object.FindAnyObjectByType<GameUIController>(FindObjectsInactive.Include);
        if (ui == null)
        {
            Debug.LogError("Open SampleScene first: no GameUIController found.");
            return;
        }

        if (RewirePauseTutorialButton(new SerializedObject(ui), ui))
        {
            EditorSceneManager.MarkSceneDirty(ui.gameObject.scene);
            Debug.Log("Pause menu Tutorial button now opens Level Select. Save the scene (Ctrl+S).");
        }
    }

    // The pause page's "Tutorial" button becomes a "Level Select" button.
    private static bool RewirePauseTutorialButton(SerializedObject uiSo, GameUIController ui)
    {
        GameObject pausePage = Prop(uiSo, "pausePage").objectReferenceValue as GameObject;
        Transform button = pausePage != null ? FindChild(pausePage.transform, "Tutorial") : null;
        if (button == null || button.GetComponent<Button>() == null)
        {
            Debug.LogError("Could not find a 'Tutorial' button on the Pause page (already rewired?).");
            return false;
        }

        Undo.RecordObject(button.gameObject, "Rename Pause Button");
        button.name = "LevelSelect";
        WireButton(button.gameObject, "Level Select", ui.ShowLevelSelect);
        return true;
    }

    // ---------- Levels ----------

    private static Level CreateLevel(LevelDef def, Transform parent, NeedleManager needle, ButtonManager buttons,
        Camera cam, Transform contentRoot, GameObject thimble)
    {
        GameObject go = new GameObject(def.ObjectName);
        Undo.RegisterCreatedObjectUndo(go, "Create Level");
        go.transform.SetParent(parent, false);
        Level level = (Level)Undo.AddComponent(go, def.Type);

        SerializedObject so = new SerializedObject(level);
        Prop(so, "displayName").stringValue = def.DisplayName;
        Prop(so, "description").stringValue = def.Description;
        Prop(so, "needleManager").objectReferenceValue = needle;
        Prop(so, "buttonManager").objectReferenceValue = buttons;
        Prop(so, "cam").objectReferenceValue = cam;
        Prop(so, "contentRoot").objectReferenceValue = contentRoot;
        SetObjectArray(Prop(so, "buttonPool"), LoadButtonPrefabs(def.Pool));
        Prop(so, "buttonGravityRange").vector2Value = def.Gravity;
        Prop(so, "rampDuration").floatValue = def.Ramp;
        Prop(so, "maxScrollSpeed").floatValue = def.MaxScroll;
        Prop(so, "easyActiveButtons").intValue = def.EasyButtons;
        Prop(so, "hardActiveButtons").intValue = def.HardButtons;
        Prop(so, "spawnObstacles").boolValue = def.Obstacles;
        SetObjectArray(Prop(so, "obstaclePrefabs"), new Object[] { thimble });
        Prop(so, "easyWallGap").floatValue = def.EasyWallGap;
        Prop(so, "hardWallGap").floatValue = def.HardWallGap;
        def.Objective?.Invoke(so);
        so.ApplyModifiedPropertiesWithoutUndo();

        go.SetActive(false);
        return level;
    }

    private static Object[] LoadButtonPrefabs(string[] fileNames)
    {
        List<Object> result = new List<Object>();
        foreach (string fileName in fileNames)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabFolder + fileName);
            ButtonCollector collector = prefab != null ? prefab.GetComponent<ButtonCollector>() : null;
            if (collector == null)
            {
                Debug.LogWarning($"Button prefab '{fileName}' not found or has no ButtonCollector; skipped.");
                continue;
            }
            result.Add(collector);
        }
        return result.ToArray();
    }

    // ---------- UI ----------

    private static GameObject BuildLevelSelectPage(GameObject deathPage, Transform pages, GameUIController ui,
        LevelManager levelManager, List<Level> levels)
    {
        GameObject page = Duplicate(deathPage, pages, "LevelSelect");
        page.SetActive(false);

        RenameAndSetText(FindChild(page.transform, "You ded"), "Title", "Select a Level");
        DestroyChild(page.transform, "Score");
        DestroyChildStartingWith(page.transform, "High Score");
        DestroyChild(page.transform, "Tutorial");

        Transform template = FindChild(page.transform, "Restart");
        if (template == null)
        {
            Debug.LogError("Death page has no 'Restart' button to use as a template.");
            return page;
        }

        for (int i = 0; i < levels.Count; i++)
        {
            GameObject entry = Duplicate(template.gameObject, template.parent, $"Level{i + 1}");
            LevelSelectButton selectButton = Undo.AddComponent<LevelSelectButton>(entry);
            TMP_Text label = entry.GetComponentInChildren<TMP_Text>(true);

            SerializedObject so = new SerializedObject(selectButton);
            Prop(so, "ui").objectReferenceValue = ui;
            Prop(so, "levelManager").objectReferenceValue = levelManager;
            Prop(so, "levelIndex").intValue = i;
            Prop(so, "nameLabel").objectReferenceValue = label;
            so.ApplyModifiedPropertiesWithoutUndo();

            WireButton(entry, $"{i + 1}. {levels[i].DisplayName}", selectButton.Select);
        }

        Undo.DestroyObjectImmediate(template.gameObject);
        return page;
    }

    private static GameObject BuildLevelCompletePage(GameObject deathPage, Transform pages, GameUIController ui,
        out TMP_Text scoreText, out GameObject nextButton)
    {
        GameObject page = Duplicate(deathPage, pages, "LevelComplete");
        page.SetActive(false);

        RenameAndSetText(FindChild(page.transform, "You ded"), "Title", "Level Complete!");
        Transform score = FindChild(page.transform, "Score");
        scoreText = score != null ? score.GetComponent<TMP_Text>() : null;
        DestroyChildStartingWith(page.transform, "High Score");

        nextButton = null;
        Transform retry = FindChild(page.transform, "Restart");
        if (retry != null)
        {
            retry.name = "Retry";
            WireButton(retry.gameObject, "Retry", ui.RetryLevel);

            nextButton = Duplicate(retry.gameObject, retry.parent, "NextLevel");
            nextButton.transform.SetSiblingIndex(retry.GetSiblingIndex());
            WireButton(nextButton, "Next Level", ui.NextLevel);
        }

        Transform select = FindChild(page.transform, "Tutorial");
        if (select != null)
        {
            select.name = "LevelSelect";
            WireButton(select.gameObject, "Level Select", ui.ShowLevelSelect);
        }

        return page;
    }

    private static void AddLevelSelectButtonToDeathPage(GameObject deathPage, GameUIController ui)
    {
        Transform template = FindChild(deathPage.transform, "Tutorial") ?? FindChild(deathPage.transform, "Restart");
        if (template == null) return;

        GameObject button = Duplicate(template.gameObject, template.parent, "LevelSelect");
        WireButton(button, "Level Select", ui.ShowLevelSelect);
    }

    private static TMP_Text BuildObjectiveText(GameObject deathPage, Transform canvas)
    {
        Transform source = FindChild(deathPage.transform, "Score");
        if (source == null) return null;

        GameObject go = Duplicate(source.gameObject, canvas, "ObjectiveText");
        RectTransform rect = (RectTransform)go.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = new Vector2(0f, -140f);
        rect.sizeDelta = new Vector2(900f, 60f);

        TMP_Text text = go.GetComponent<TMP_Text>();
        text.text = "Objective";
        text.alignment = TextAlignmentOptions.Center;
        text.raycastTarget = false;

        go.SetActive(false);
        return text;
    }

    private static void WireButton(GameObject buttonObject, string label, UnityAction action)
    {
        Button button = buttonObject.GetComponent<Button>();
        if (button != null)
        {
            Undo.RecordObject(button, "Wire Button");
            for (int i = button.onClick.GetPersistentEventCount() - 1; i >= 0; i--)
            {
                UnityEventTools.RemovePersistentListener(button.onClick, i);
            }
            UnityEventTools.AddPersistentListener(button.onClick, action);
            EditorUtility.SetDirty(button);
        }

        TMP_Text text = buttonObject.GetComponentInChildren<TMP_Text>(true);
        if (text != null)
        {
            Undo.RecordObject(text, "Set Button Label");
            text.text = label;
            EditorUtility.SetDirty(text);
        }
    }

    // ---------- Scene / prefab utilities ----------

    private static void RemoveMissingScripts()
    {
        // The deleted ButtonDrop component leaves a missing-script entry behind.
        foreach (GameObject root in EditorSceneManager.GetActiveScene().GetRootGameObjects())
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                GameObject go = t.gameObject;
                if (GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go) == 0) continue;

                Undo.RegisterCompleteObjectUndo(go, "Remove Missing Scripts");
                GameObjectUtility.RemoveMonoBehavioursWithMissingScript(go);
                Debug.Log($"Removed missing script(s) from '{go.name}'.", go);

                // ButtonDrop lived alone on an otherwise empty "ButtonManager" object.
                if (go.name == "ButtonManager" && go.transform.childCount == 0 &&
                    go.GetComponents<Component>().Length == 1)
                {
                    Undo.DestroyObjectImmediate(go);
                }
            }
        }
    }

    private static void EnsureWallOnPrefab(string path)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            if (root.GetComponent<Wall>() == null)
            {
                root.AddComponent<Wall>(); // edit-time prefab change, saved to the asset
                PrefabUtility.SaveAsPrefabAsset(root, path);
                Debug.Log($"Added Wall component to {path}.");
            }
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static GameObject Duplicate(GameObject source, Transform parent, string name)
    {
        GameObject copy = Object.Instantiate(source, parent, false);
        copy.name = name;
        Undo.RegisterCreatedObjectUndo(copy, "Create " + name);
        return copy;
    }

    private static Transform FindChild(Transform root, string name)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t != root && t.name == name) return t;
        }
        return null;
    }

    private static void DestroyChild(Transform root, string name)
    {
        Transform child = FindChild(root, name);
        if (child != null) Undo.DestroyObjectImmediate(child.gameObject);
    }

    private static void DestroyChildStartingWith(Transform root, string prefix)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t != root && t.name.StartsWith(prefix, StringComparison.Ordinal))
            {
                Undo.DestroyObjectImmediate(t.gameObject);
                return;
            }
        }
    }

    private static void RenameAndSetText(Transform target, string newName, string text)
    {
        if (target == null) return;

        target.name = newName;
        TMP_Text tmp = target.GetComponent<TMP_Text>();
        if (tmp != null) tmp.text = text;
    }

    private static void SetObjectArray(SerializedProperty property, Object[] items)
    {
        property.arraySize = items.Length;
        for (int i = 0; i < items.Length; i++)
        {
            property.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
        }
    }

    private static SerializedProperty Prop(SerializedObject so, string name)
    {
        SerializedProperty property = so.FindProperty(name);
        if (property == null)
        {
            throw new InvalidOperationException(
                $"Serialized field '{name}' not found on {so.targetObject.GetType().Name}.");
        }
        return property;
    }
}
