using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

/// <summary>
/// Tools > Audio > Create Game Mixer: builds Assets/Audio/GameMixer.mixer with the game's sound categories and one
/// exposed volume parameter per group (named "&lt;Group&gt;Volume", used by GameAudio and a future options menu):
///   Master
///   ├ Music      (chase tension loop)
///   ├ SFX
///   │  ├ Player  (dog: footsteps, bark, sniff)
///   │  ├ Enemies (enemy footsteps, gunshots)  - boosted while the dog listens
///   │  └ World   (level sounds, later)          - boosted while the dog listens
///   ├ Ambience   (background beds, later)
///   └ UI         (instinct / chase-end cues, menus)
/// Missing groups/parameters are added to an existing mixer (it is never recreated: scenes reference it by GUID).
/// Tools > Audio > Add Game Audio To Open Scene adds the GameAudio object that routes and controls it.
/// Unity has no public API for building mixers: this uses the editor's internal AudioMixerController by reflection
/// (may need updating in a future Unity).
/// </summary>
public static class GameMixerSetup
{
    public const string MixerPath = "Assets/Audio/GameMixer.mixer";

    private static readonly (string name, string parent)[] Groups =
    {
        ("Music", "Master"), ("SFX", "Master"), ("Player", "SFX"), ("Enemies", "SFX"), ("World", "SFX"),
        ("Ambience", "Master"), ("UI", "Master"),
    };

    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    [MenuItem("Tools/Audio/Create Game Mixer")]
    private static void CreateFromMenu() => Debug.Log(CreateOrUpdate());

    [MenuItem("Tools/Audio/Add Game Audio To Open Scene")]
    private static void AddFromMenu() => Debug.Log(AddToOpenScene());

    /// <summary>Creates the mixer (or completes an existing one). Returns a report.</summary>
    public static string CreateOrUpdate()
    {
        Assembly editor = typeof(Editor).Assembly;
        Type controllerType = editor.GetType("UnityEditor.Audio.AudioMixerController");
        Type groupType = editor.GetType("UnityEditor.Audio.AudioMixerGroupController");
        Type pathType = editor.GetType("UnityEditor.Audio.AudioGroupParameterPath");
        Type exposedType = editor.GetType("UnityEditor.Audio.ExposedAudioParameter");
        if (controllerType == null || groupType == null || pathType == null || exposedType == null)
            return "[GameMixerSetup] Unity's internal mixer API changed: create the mixer by hand (see the class summary).";

        var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
        bool created = false;
        if (mixer == null)
        {
            controllerType.GetMethod("CreateMixerControllerAtPath", Any).Invoke(null, new object[] { MixerPath });
            AssetDatabase.Refresh();
            mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
            created = true;
        }
        if (mixer == null)
            return "[GameMixerSetup] Could not create " + MixerPath + ".";

        // Groups by name.
        var byName = new Dictionary<string, AudioMixerGroup>();
        foreach (AudioMixerGroup g in mixer.FindMatchingGroups(string.Empty))
            byName[g.name] = g;

        int addedGroups = 0;
        foreach (var (name, parent) in Groups)
        {
            if (byName.ContainsKey(name)) continue;
            var group = (AudioMixerGroup)controllerType.GetMethod("CreateNewGroup", Any).Invoke(mixer, new object[] { name, false });
            controllerType.GetMethod("AddChildToParent", Any).Invoke(mixer, new object[] { group, byName[parent] });
            byName[name] = group;
            addedGroups++;
        }

        // A new mixer has no group view, and the Audio Mixer window only lists the groups of the current view:
        // (re)write one view with every group.
        Type viewType = editor.GetType("UnityEditor.Audio.MixerGroupView");
        if (viewType != null)
        {
            var guids = new List<GUID>();
            foreach (AudioMixerGroup g in mixer.FindMatchingGroups(string.Empty))
                guids.Add((GUID)groupType.GetProperty("groupID", Any).GetValue(g));
            object view = Activator.CreateInstance(viewType);
            viewType.GetField("guids", Any).SetValue(view, guids.ToArray());
            viewType.GetField("name", Any).SetValue(view, "View");
            Array views = Array.CreateInstance(viewType, 1);
            views.SetValue(view, 0);
            controllerType.GetProperty("views", Any).SetValue(mixer, views);
            controllerType.GetProperty("currentViewIndex", Any).SetValue(mixer, 0);
        }

        // Expose each group's volume as "<Group>Volume".
        int exposed = 0;
        PropertyInfo exposedProp = controllerType.GetProperty("exposedParameters", Any);
        FieldInfo nameField = exposedType.GetField("name", Any);
        FieldInfo guidField = exposedType.GetField("guid", Any);
        foreach (KeyValuePair<string, AudioMixerGroup> pair in byName)
        {
            string paramName = pair.Key + "Volume";
            if (mixer.GetFloat(paramName, out _)) continue;

            object guid = groupType.GetMethod("GetGUIDForVolume", Any).Invoke(pair.Value, null);
            if (!(bool)controllerType.GetMethod("ContainsExposedParameter", Any).Invoke(mixer, new[] { guid }))
            {
                object path = Activator.CreateInstance(pathType, pair.Value, guid);
                controllerType.GetMethod("AddExposedParameter", Any).Invoke(mixer, new[] { path });
            }

            // Rename it (Unity names new ones "MyExposedParam").
            var list = (Array)exposedProp.GetValue(mixer);
            for (int i = 0; i < list.Length; i++)
            {
                object p = list.GetValue(i);
                if (!guidField.GetValue(p).Equals(guid)) continue;
                nameField.SetValue(p, paramName);
                list.SetValue(p, i);
            }
            exposedProp.SetValue(mixer, list);
            exposed++;
        }

        EditorUtility.SetDirty(mixer);
        AssetDatabase.SaveAssets();

        var names = new List<string>();
        foreach (var (name, _) in Groups) names.Add(name);
        return "[GameMixerSetup] " + (created ? "Created " : "Updated ") + MixerPath + ": +" + addedGroups + " groups, +" + exposed +
               " exposed volumes (Master, " + string.Join(", ", names) + ").";
    }

    /// <summary>Adds (or updates) the GameAudio object in the open scene, linked to the mixer.</summary>
    public static string AddToOpenScene()
    {
        var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
        if (mixer == null)
        {
            CreateOrUpdate();
            mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
        }

        GameAudio audio = UnityEngine.Object.FindAnyObjectByType<GameAudio>();
        if (audio == null)
        {
            var go = new GameObject("GameAudio");
            Undo.RegisterCreatedObjectUndo(go, "Add Game Audio");
            audio = go.AddComponent<GameAudio>();
        }
        Undo.RecordObject(audio, "Link Game Mixer");
        audio.mixer = mixer;
        EditorUtility.SetDirty(audio);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(audio.gameObject.scene);
        return "[GameMixerSetup] GameAudio in " + audio.gameObject.scene.name + " uses " + MixerPath + ".";
    }
}
