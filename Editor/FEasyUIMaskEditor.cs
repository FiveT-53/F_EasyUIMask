using System.Collections.Generic;
using F_EasyUIMask;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

[CustomEditor(typeof(FEasyUIMask))]
public class FEasyUIMaskEditor : Editor
{
    private bool showGraphic, showQuality, showResources, showSources, showEdges;
    internal FEasyUIMask Mask { get { return target as FEasyUIMask; } }
    private void OnEnable() { FEasyUIMaskPreviewQueue.Register(this); }
    private void OnDisable() { FEasyUIMaskPreviewQueue.Unregister(this); }

    public override void OnInspectorGUI()
    {
        if (targets.Length != 1 || serializedObject.isEditingMultipleObjects)
        { EditorGUILayout.HelpBox("Select one precision mask to edit.", MessageType.Info); return; }
        FEasyUIMask mask = Mask;
        if (mask == null) return;
        serializedObject.Update();
        using (new EditorGUI.DisabledScope(true))
            EditorGUILayout.PropertyField(serializedObject.FindProperty("m_Script"));
        EditorGUILayout.LabelField("Precision Mask", EditorStyles.boldLabel);
        SerializedProperty useList = serializedObject.FindProperty("useTargetList");
        SerializedProperty targetUI = serializedObject.FindProperty("targetUI");
        if (!useList.boolValue)
        {
            EditorGUILayout.PropertyField(targetUI, new GUIContent("Target UI"));
            RectTransform rect = targetUI.objectReferenceValue as RectTransform;
            Image image = rect == null ? null : rect.GetComponent<Image>();
            if (image != null && image.GetType() == typeof(Image))
                EditorGUILayout.LabelField("Target Image Type", image.type.ToString());
            else if (rect != null)
                EditorGUILayout.HelpBox("Choose a standard Image, or use a target list for a container.", MessageType.Warning);
        }
        EditorGUILayout.PropertyField(serializedObject.FindProperty("invertMask"), new GUIContent("Invert Mask", "Cut holes in the overlay."));
        bool shapeChanged = serializedObject.hasModifiedProperties;
        EditorGUILayout.PropertyField(serializedObject.FindProperty("m_Color"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("m_RaycastTarget"));
        bool appearanceOnly = !shapeChanged && serializedObject.hasModifiedProperties;
        EditorGUI.BeginChangeCheck();
        EditorGUILayout.PropertyField(useList, new GUIContent("Use Target List", "Use the list alone. Target UI is kept for switching back."));
        if (useList.boolValue)
        {
            DrawSources(targetUI);
            EditorGUILayout.HelpBox("Refresh after layout, scrolling or list changes. Each exclusion removes a branch only from its own source.", MessageType.Info);
        }
        else
        {
            SerializedProperty clipping = serializedObject.FindProperty("applyTargetClipping");
            EditorGUILayout.PropertyField(clipping);
            if (clipping.boolValue)
                EditorGUILayout.HelpBox("Refresh after the target or its Mask / RectMask2D ancestors change.", MessageType.Info);
            else
            {
                EditorGUILayout.PropertyField(serializedObject.FindProperty("realTimeUpdate"));
                if (!serializedObject.FindProperty("realTimeUpdate").boolValue)
                    EditorGUILayout.HelpBox("After the target moves or changes, use Refresh Preview or call RefreshMask() in play mode.", MessageType.Info);
            }
        }

        showEdges = EditorGUILayout.Foldout(showEdges, "Edges (screen pixels)", true);
        if (showEdges)
        {
            EditorGUILayout.PropertyField(serializedObject.FindProperty("margin"));
            SerializedProperty stroke = serializedObject.FindProperty("strokeWidth");
            EditorGUILayout.PropertyField(stroke);
            if (stroke.floatValue > 0) EditorGUILayout.PropertyField(serializedObject.FindProperty("strokeColor"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("feather"));
            EditorGUILayout.HelpBox("Margin expands or contracts the merged shape and hit area. Stroke and feather affect only the appearance.", MessageType.Info);
        }
        showQuality = EditorGUILayout.Foldout(showQuality, "Quality", true);
        if (showQuality)
        {
            EditorGUILayout.PropertyField(serializedObject.FindProperty("alphaThreshold"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("maxTextureSize"));
            EditorGUILayout.HelpBox("Uses the mesh and Sprite alpha of standard Images. Tint and CanvasGroup alpha are ignored. "
                + "Custom materials, mesh effects and split alpha are unsupported. Two full 2048² RGBA32 slots use about 64 MiB for GPU and CPU data.", MessageType.Info);
        }
        showGraphic = EditorGUILayout.Foldout(showGraphic, "Graphic", true);
        if (showGraphic)
            DrawPropertiesExcluding(serializedObject, "m_Script", "m_Material", "m_Color", "m_RaycastTarget", "targetUI",
                "useTargetList", "targets", "applyTargetClipping", "realTimeUpdate", "invertMask", "alphaThreshold", "maxTextureSize",
                "extractionTemplate", "coverageTemplate", "margin", "strokeWidth", "strokeColor", "feather");

        if (mask.IsReady)
        {
            Vector2 texel = mask.EffectiveTexelSize;
            EditorGUILayout.LabelField("Committed texel (screen pixels)", texel.x.ToString("0.###") + " × " + texel.y.ToString("0.###"));
        }
        showResources = EditorGUILayout.Foldout(showResources, "Package Resources", true);
        if (showResources)
        {
            EditorGUILayout.PropertyField(serializedObject.FindProperty("extractionTemplate"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("coverageTemplate"));
            if (GUILayout.Button("Restore Package Resources")) AssignPackageResources(serializedObject);
        }
        bool otherChange = EditorGUI.EndChangeCheck();
        ApplyProperties(mask, serializedObject, appearanceOnly && !otherChange);
        if (GUILayout.Button("Refresh Preview")) FEasyUIMaskPreviewQueue.Request(mask);
        if (!mask.isActiveAndEnabled)
            EditorGUILayout.HelpBox("Preview is paused while this object or component is disabled.", MessageType.Info);
        else if (!string.IsNullOrEmpty(mask.FailureReason))
            EditorGUILayout.HelpBox(mask.FailureReason, MessageType.Warning);
        else if (mask.IsReady && mask.CommittedRevision != mask.RequestedRevision)
            EditorGUILayout.LabelField("State", "Using #" + mask.CommittedRevision + ", waiting for #" + mask.RequestedRevision);
        else
            EditorGUILayout.LabelField("State", mask.IsPreparing
                ? (mask.IsReady ? "Preparing; previous snapshot retained" : "Preparing first snapshot")
                : (mask.IsReady ? "Ready" : "Waiting for preview"));
    }

    private static void ApplyProperties(FEasyUIMask mask, SerializedObject serialized, bool appearanceOnly)
    {
        // Preserve any earlier validation request. A tint or raycast change alone
        // dirties the Graphic without resampling a target that may have moved.
        bool pending = appearanceOnly && mask.ConsumeEditorRefreshRequest();
        if (serialized.ApplyModifiedProperties())
        {
            if (appearanceOnly && !pending)
            {
                mask.ConsumeEditorRefreshRequest();
                mask.SetAllDirty();
                EditorApplication.QueuePlayerLoopUpdate();
                SceneView.RepaintAll();
            }
            else pending = true;
        }
        if (pending) FEasyUIMaskPreviewQueue.Request(mask);
    }

    private void DrawSources(SerializedProperty single)
    {
        SerializedProperty list = serializedObject.FindProperty("targets");
        int remove = -1;
        for (int i = 0; i < list.arraySize; i++)
        {
            SerializedProperty item = list.GetArrayElementAtIndex(i);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.PropertyField(item.FindPropertyRelative("target"), new GUIContent("Source " + (i + 1)));
                    if (GUILayout.Button("Remove", GUILayout.Width(64))) remove = i;
                }
                SerializedProperty children = item.FindPropertyRelative("includeChildren");
                EditorGUILayout.PropertyField(children);
                EditorGUILayout.PropertyField(item.FindPropertyRelative("applyClipping"));
                if (children.boolValue)
                    EditorGUILayout.PropertyField(item.FindPropertyRelative("exclusions"), true);
            }
        }
        if (remove >= 0) list.DeleteArrayElementAtIndex(remove);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Add Source")) AddSource(list, null);
            if (single.objectReferenceValue != null && GUILayout.Button("Add Target UI"))
                AddSource(list, single.objectReferenceValue);
        }
        IReadOnlyList<string> report = Mask.SourceReport;
        if (report.Count == 0) return;
        showSources = EditorGUILayout.Foldout(showSources, "Last Collection (" + report.Count + ")", true);
        if (showSources)
            foreach (string line in report)
                EditorGUILayout.LabelField(line, EditorStyles.wordWrappedMiniLabel);
    }

    private static void AddSource(SerializedProperty list, Object target)
    {
        int index = list.arraySize++;
        SerializedProperty item = list.GetArrayElementAtIndex(index);
        item.FindPropertyRelative("target").objectReferenceValue = target;
        item.FindPropertyRelative("includeChildren").boolValue = false;
        item.FindPropertyRelative("applyClipping").boolValue = false;
        item.FindPropertyRelative("exclusions").ClearArray();
    }

    private static void AssignPackageResources(SerializedObject serialized)
    {
        // Resolve relative to the package's own script, so Assets copies and UPM use one path.
        string scriptPath = AssetDatabase.GetAssetPath(serialized.FindProperty("m_Script").objectReferenceValue);
        string folder = System.IO.Path.GetDirectoryName(scriptPath).Replace('\\', '/');
        serialized.FindProperty("extractionTemplate").objectReferenceValue =
            AssetDatabase.LoadAssetAtPath<Material>(folder + "/PrecisionAlphaExtraction.mat");
        serialized.FindProperty("coverageTemplate").objectReferenceValue =
            AssetDatabase.LoadAssetAtPath<Material>(folder + "/PrecisionCoverage.mat");
    }
}

[InitializeOnLoad]
internal static class FEasyUIMaskPreviewQueue
{
    private static readonly HashSet<FEasyUIMaskEditor> Editors = new HashSet<FEasyUIMaskEditor>();
    private static readonly HashSet<FEasyUIMask> Pending = new HashSet<FEasyUIMask>();
    private sealed class Preview
    {
        internal FEasyUIMask Mask;
        internal bool Ready, Preparing;
    }
    private static readonly Dictionary<FEasyUIMask, Preview> Previews = new Dictionary<FEasyUIMask, Preview>();
    private static readonly List<Preview> Work = new List<Preview>();
    private static readonly List<FEasyUIMask> Retire = new List<FEasyUIMask>();
    private static readonly List<FEasyUIMask> Requests = new List<FEasyUIMask>();
    private static readonly List<FEasyUIMaskEditor> Repaints = new List<FEasyUIMaskEditor>();
    private static GameObject selectedObject;
    private static FEasyUIMask selectedMask;
    private static bool singleSelection, clearing;

    static FEasyUIMaskPreviewQueue()
    {
        EditorApplication.update += Update;
        Undo.undoRedoPerformed += RefreshObserved;
        Selection.selectionChanged += SelectionChanged;
        EditorApplication.playModeStateChanged += PlayModeChanged;
        AssemblyReloadEvents.beforeAssemblyReload += Shutdown;
        EditorApplication.quitting += Shutdown;
        CacheSelection();
    }
    internal static void Register(FEasyUIMaskEditor editor)
    {
        Editors.Add(editor);
        FEasyUIMask mask = editor.Mask;
        if (mask != null && singleSelection && selectedObject == mask.gameObject) selectedMask = mask;
        EnsurePreview(mask);
    }
    internal static void Unregister(FEasyUIMaskEditor editor)
    {
        Editors.Remove(editor);
        // Unity may replace Editors while the same object remains selected.
        // Selection/stage/object lifetime owns the preview, not this observer.
    }
    internal static void Request(FEasyUIMask mask)
    { if (mask != null) { EnsurePreview(mask); Pending.Add(mask); } }
    private static bool IsAvailable(FEasyUIMask mask)
    {
        return mask != null && !EditorUtility.IsPersistent(mask) && mask.isActiveAndEnabled
            && mask.gameObject.scene.IsValid() && mask.gameObject.scene.isLoaded
            && StageUtility.GetStageHandle(mask.gameObject).Equals(StageUtility.GetCurrentStageHandle());
    }
    private static bool CanPreview(FEasyUIMask mask)
    {
        return IsAvailable(mask) && !Application.IsPlaying(mask.gameObject)
            && singleSelection && selectedObject == mask.gameObject;
    }
    private static void EnsurePreview(FEasyUIMask mask)
    {
        if (clearing || !CanPreview(mask) || Previews.ContainsKey(mask)) return;
        Previews.Add(mask, new Preview { Mask = mask });
        Pending.Add(mask);
    }
    private static bool SameStage(FEasyUIMask mask)
    {
        // List entries are checked individually during collection, never polled by the preview queue.
        return mask.useTargetList || mask.targetUI == null || (!EditorUtility.IsPersistent(mask.targetUI)
            && mask.targetUI.gameObject.scene.IsValid() && mask.targetUI.gameObject.scene.isLoaded
            && StageUtility.GetStageHandle(mask.targetUI.gameObject).Equals(StageUtility.GetStageHandle(mask.gameObject)));
    }
    private static void CacheSelection()
    {
        selectedObject = Selection.activeGameObject;
        singleSelection = selectedObject != null && Selection.gameObjects.Length == 1;
        selectedMask = singleSelection ? selectedObject.GetComponent<FEasyUIMask>() : null;
    }
    private static void Update()
    {
        if (EditorApplication.isCompiling || (!EditorApplication.isPlaying && EditorApplication.isPlayingOrWillChangePlaymode)) return;
        // Selection.selectionChanged may be delayed while a view or stage is switching.
        if (selectedObject != Selection.activeGameObject) SelectionChanged();
        Editors.RemoveWhere(editor => editor == null);
        EnsurePreview(selectedMask);
        Work.Clear();
        foreach (Preview preview in Previews.Values) Work.Add(preview);
        bool repaint = false;
        // Refresh can rebuild the Inspector and change its Editor registrations.
        // Iterate object sessions through a reusable work list instead.
        foreach (Preview preview in Work)
        {
            FEasyUIMask mask = preview.Mask;
            Preview current;
            if (!Previews.TryGetValue(mask, out current) || current != preview) continue;
            if (!CanPreview(mask))
            {
                Previews.Remove(mask); Pending.Remove(mask);
                if (mask != null) mask.ReleaseEditorPreview();
                continue;
            }
            bool force = Pending.Remove(mask) | mask.ConsumeEditorRefreshRequest();
            try
            {
                mask.RefreshEditorPreview(force, SameStage(mask));
                repaint |= force || mask.IsPreparing || preview.Ready != mask.IsReady || preview.Preparing != mask.IsPreparing;
                preview.Ready = mask.IsReady; preview.Preparing = mask.IsPreparing;
            }
            catch (System.Exception exception) { Debug.LogException(exception, mask); }
        }
        Requests.Clear();
        foreach (FEasyUIMask mask in Pending)
            if (!Previews.ContainsKey(mask)) Requests.Add(mask);
        foreach (FEasyUIMask mask in Requests)
        {
            Pending.Remove(mask);
            // Actual playing instances retain their LateUpdate path. Inspector
            // requests queue work without activating the host or its parents.
            if (!IsAvailable(mask) || !Application.IsPlaying(mask.gameObject)) continue;
            try { mask.RefreshEditorPreview(true, SameStage(mask)); repaint = true; }
            catch (System.Exception exception) { Debug.LogException(exception, mask); }
        }
        if (repaint)
        {
            EditorApplication.QueuePlayerLoopUpdate(); SceneView.RepaintAll();
            Repaints.Clear();
            foreach (FEasyUIMaskEditor editor in Editors) if (editor != null) Repaints.Add(editor);
            foreach (FEasyUIMaskEditor editor in Repaints) if (editor != null) editor.Repaint();
        }
    }
    private static void RefreshObserved()
    {
        Request(selectedMask);
        foreach (FEasyUIMaskEditor editor in Editors) if (editor != null) Request(editor.Mask);
    }
    private static void ClearPreviews()
    {
        if (clearing) return;
        clearing = true;
        try
        {
            Retire.Clear();
            foreach (FEasyUIMask mask in Previews.Keys) Retire.Add(mask);
            Previews.Clear(); Pending.Clear();
            foreach (FEasyUIMask mask in Retire) if (mask != null) mask.ReleaseEditorPreview();
            Retire.Clear();
        }
        finally { clearing = false; }
    }
    private static void SelectionChanged()
    {
        FEasyUIMask previous = selectedMask;
        CacheSelection();
        if (previous != selectedMask) ClearPreviews();
        EnsurePreview(selectedMask);
    }
    private static void PlayModeChanged(PlayModeStateChange state)
    {
        ClearPreviews();
        if (state == PlayModeStateChange.EnteredEditMode || state == PlayModeStateChange.EnteredPlayMode)
        { CacheSelection(); EnsurePreview(selectedMask); RefreshObserved(); }
    }
    private static void Shutdown()
    {
        ClearPreviews();
        EditorApplication.update -= Update;
        Undo.undoRedoPerformed -= RefreshObserved;
        Selection.selectionChanged -= SelectionChanged;
        EditorApplication.playModeStateChanged -= PlayModeChanged;
        AssemblyReloadEvents.beforeAssemblyReload -= Shutdown;
        EditorApplication.quitting -= Shutdown;
        Editors.Clear();
    }
}
