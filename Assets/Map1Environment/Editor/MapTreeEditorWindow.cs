using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Map1Environment
{
    public sealed class MapTreeEditorWindow : EditorWindow
    {
        private const string EnvironmentPath = "Assets/Map1Environment";
        private const string ScenePath = EnvironmentPath + "/Map1_Showcase.unity";
        private const int MatrixBytes = 12 * sizeof(float);

        [SerializeField] private Vector3[] offsets = Array.Empty<Vector3>();
        [SerializeField] private string baseline;
        private MapInstanceRenderer renderer;
        private byte[][] original;
        private string[] paths;
        private (int variant, int index, Vector3 root)[] points;
        private int selected = -1;
        private Label status;
        private Button save;
        private Button reset;
        private string error;

        [MenuItem("Tools/Map1/Edit Trees")]
        private static void Open()
        {
            bool alreadyOpen = HasOpenInstances<MapTreeEditorWindow>();
            var window = GetWindow<MapTreeEditorWindow>("Edit Trees");
            window.minSize = new Vector2(320, 130);
            if (!alreadyOpen && !window.docked)
                window.position = new Rect(window.position.position, new Vector2(390, 150));
            window.Show();
        }

        private void OnEnable()
        {
            saveChangesMessage = "Simpan perubahan posisi pohon ke Map1?";
            SceneView.duringSceneGui += DrawScene;
            Undo.undoRedoPerformed += RefreshPreview;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorSceneManager.activeSceneChangedInEditMode += OnSceneChanged;
        }

        private void OnDisable()
        {
            SceneView.duringSceneGui -= DrawScene;
            Undo.undoRedoPerformed -= RefreshPreview;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorSceneManager.activeSceneChangedInEditMode -= OnSceneChanged;
            if (renderer)
                renderer.SetEditorTreeOffsets(null);
            SceneView.RepaintAll();
        }

        public void CreateGUI()
        {
            var panel = rootVisualElement;
            panel.Clear();
            var hint = new HelpBox("Klik titik biru di pangkal pohon, lalu tarik panah. Simpan posisi setelah selesai.", HelpBoxMessageType.Info);
            panel.Add(hint);
            status = new Label();
            panel.Add(status);
            save = new Button(SaveChanges) { text = "Simpan Posisi" };
            panel.Add(save);
            reset = new Button(DiscardChanges) { text = "Batalkan Geseran" };
            panel.Add(reset);
            LoadTrees();
        }

        private void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode && renderer)
                renderer.SetEditorTreeOffsets(null);
            if (state == PlayModeStateChange.EnteredEditMode)
                LoadTrees();
        }

        private void OnSceneChanged(Scene previous, Scene current) => LoadTrees();

        private void LoadTrees()
        {
            if (renderer)
                renderer.SetEditorTreeOffsets(null);
            renderer = null;
            points = null;
            selected = -1;
            error = null;

            var scene = SceneManager.GetActiveScene();
            if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path != ScenePath)
            {
                UpdatePanel();
                return;
            }

            try
            {
                var map = scene.GetRootGameObjects().Single(g => g.name == "Map1");
                var target = map.transform.Find("Trees (GPU Instanced)").GetComponent<MapInstanceRenderer>();
                if (target.Variants.Count != 2)
                    throw new InvalidDataException("Susunan dua varian pohon berubah.");

                original = new byte[target.Variants.Count][];
                paths = new string[target.Variants.Count];
                var roots = new List<(int variant, int index, Vector3 root)>();
                for (int i = 0; i < target.Variants.Count; i++)
                {
                    var variant = target.Variants[i];
                    int model = i + 1;
                    paths[i] = AssetDatabase.GetAssetPath(variant.transforms);
                    if (variant.grass || paths[i] != $"{EnvironmentPath}/Instances/Pohon{model}_Roadside.bytes")
                        throw new InvalidDataException($"Data posisi Pohon{model} tidak cocok.");

                    original[i] = variant.transforms.bytes;
                    if (original[i].Length != variant.batchCounts.Sum() * MatrixBytes)
                        throw new InvalidDataException($"Jumlah posisi Pohon{model} tidak cocok.");

                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{EnvironmentPath}/Trees/Pohon{model}.prefab");
                    var mesh = prefab.GetComponentsInChildren<MeshFilter>(true).Single(f => f.sharedMesh == variant.mesh);
                    var treeToMesh = (prefab.transform.worldToLocalMatrix * mesh.transform.localToWorldMatrix).inverse;

                    using var reader = new BinaryReader(new MemoryStream(original[i], false));
                    for (int j = 0; j < original[i].Length / MatrixBytes; j++)
                    {
                        var placement = MapInstanceRenderer.ReadMatrix(reader) * treeToMesh;
                        roots.Add((i, j, placement.MultiplyPoint3x4(Vector3.zero)));
                    }
                }

                var fingerprint = string.Join("|", original.Select(bytes => Hash128.Compute(bytes).ToString()));
                if (baseline != fingerprint || offsets.Length != roots.Count)
                    offsets = new Vector3[roots.Count];
                baseline = fingerprint;
                renderer = target;
                points = roots.ToArray();
                RefreshPreview();
            }
            catch (Exception exception)
            {
                error = exception.Message;
                UpdatePanel();
            }
        }

        private void DrawScene(SceneView view)
        {
            if (!renderer || points == null || EditorApplication.isPlayingOrWillChangePlaymode ||
                PrefabStageUtility.GetCurrentPrefabStage() != null)
                return;

            var map = renderer.transform;
            using (new Handles.DrawingScope(new Color(0.27f, 0.78f, 1f)))
            {
                var oldZTest = Handles.zTest;
                Handles.zTest = CompareFunction.Always;
                try
                {
                    for (int i = 0; i < points.Length; i++)
                    {
                        if (i == selected)
                            continue;

                        var marker = map.TransformPoint(points[i].root + offsets[i]) + Vector3.up * 0.45f;
                        float size = HandleUtility.GetHandleSize(marker) * 0.065f;
                        if (Handles.Button(marker, view.camera.transform.rotation, size, size * 1.3f, Handles.DotHandleCap))
                        {
                            selected = i;
                            UpdatePanel();
                            view.Repaint();
                            return;
                        }
                    }
                }
                finally
                {
                    Handles.zTest = oldZTest;
                }
            }

            if (selected < 0)
                return;

            var current = map.TransformPoint(points[selected].root + offsets[selected]);
            EditorGUI.BeginChangeCheck();
            var moved = Handles.PositionHandle(current, Quaternion.identity);
            if (EditorGUI.EndChangeCheck())
                MoveSelected(map.InverseTransformPoint(moved) - points[selected].root);
        }

        private void MoveSelected(Vector3 offset)
        {
            Undo.RecordObject(this, "Geser Pohon");
            offsets[selected] = offset;
            error = null;
            RefreshPreview();
        }

        private void RefreshPreview()
        {
            if (renderer && points != null && !EditorApplication.isPlayingOrWillChangePlaymode)
            {
                var preview = new Dictionary<(MapInstanceRenderer.Variant, int), Vector3>();
                for (int i = 0; i < points.Length; i++)
                {
                    var (variant, index, _) = points[i];
                    if (!offsets[i].Equals(Vector3.zero))
                        preview[(renderer.Variants[variant], index)] = offsets[i];
                }
                renderer.SetEditorTreeOffsets(preview.Count == 0 ? null : preview);
                SceneView.RepaintAll();
            }

            UpdatePanel();
        }

        private void UpdatePanel()
        {
            int changed = offsets.Count(p => !p.Equals(Vector3.zero));
            hasUnsavedChanges = changed > 0;
            if (status == null)
                return;

            status.text = error ?? (!renderer
                ? "Buka Map1_Showcase dalam Edit Mode."
                : $"Total {points.Length} pohon · {changed} posisi belum disimpan");
            if (selected >= 0 && error == null)
            {
                var (variant, index, _) = points[selected];
                status.text += $"\nDipilih Pohon{variant + 1} #{index + 1}";
            }
            save.SetEnabled(renderer && changed > 0 && !EditorApplication.isPlayingOrWillChangePlaymode);
            reset.SetEnabled(changed > 0);
        }

        public override void SaveChanges()
        {
            if (!renderer || points == null || EditorApplication.isPlayingOrWillChangePlaymode)
                return;

            var written = new List<int>();
            try
            {
                for (int i = 0; i < paths.Length; i++)
                {
                    if (AssetDatabase.GetAssetPath(renderer.Variants[i].transforms) != paths[i] ||
                        !File.ReadAllBytes(paths[i]).SequenceEqual(original[i]))
                        throw new IOException("Data pohon berubah. Batalkan geseran lalu buka kembali Edit Trees.");
                }

                for (int variant = 0; variant < paths.Length; variant++)
                {
                    using var data = new MemoryStream((byte[])original[variant].Clone(), true);
                    using var writer = new BinaryWriter(data);
                    bool changed = false;
                    for (int i = 0; i < points.Length; i++)
                    {
                        if (points[i].variant != variant || offsets[i].Equals(Vector3.zero))
                            continue;

                        for (int row = 0; row < 3; row++)
                        {
                            data.Position = points[i].index * MatrixBytes + (row * 4 + 3) * sizeof(float);
                            float position = BitConverter.ToSingle(original[variant], (int)data.Position);
                            writer.Write(position + offsets[i][row]);
                        }
                        changed = true;
                    }

                    if (!changed)
                        continue;

                    written.Add(variant);
                    var updated = data.ToArray();
                    File.WriteAllBytes(paths[variant], updated);
                    AssetDatabase.ImportAsset(paths[variant], ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                    var imported = AssetDatabase.LoadAssetAtPath<TextAsset>(paths[variant]);
                    if (!imported || !imported.bytes.SequenceEqual(updated))
                        throw new IOException($"Unity gagal mengimpor posisi Pohon{variant + 1}.");
                }
            }
            catch (Exception exception)
            {
                foreach (int variant in written)
                {
                    File.WriteAllBytes(paths[variant], original[variant]);
                    AssetDatabase.ImportAsset(paths[variant], ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                }
                error = exception.Message;
                UpdatePanel();
                return;
            }

            Undo.ClearUndo(this);
            base.SaveChanges();
            LoadTrees();
        }

        public override void DiscardChanges()
        {
            Undo.ClearUndo(this);
            Array.Clear(offsets, 0, offsets.Length);
            error = null;
            base.DiscardChanges();
            LoadTrees();
        }
    }
}
