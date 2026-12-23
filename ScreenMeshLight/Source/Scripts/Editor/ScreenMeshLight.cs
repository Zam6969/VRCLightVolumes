using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEngine.Rendering;

namespace VRCLightVolumes {
    public sealed partial class DomeMeshLightVolumeWizard {
        [SerializeField] private bool _screenMode;
        [SerializeField] private bool _flipSide;
        [SerializeField] private Vector2 _screenScale = Vector2.one, _screenOffset;
        private string _status;

        [MenuItem("Tools/Light Volumes/Set Up Screen Mesh Light")]
        private static void OpenScreen() {
            OpenScreenFor(Selection.activeGameObject == null ? null : Selection.activeGameObject.GetComponent<Renderer>());
        }

        [MenuItem("CONTEXT/MeshRenderer/Set Up Screen Mesh Light")]
        private static void ScreenContext(MenuCommand command) {
            OpenScreenFor(command.context as Renderer);
        }

        private static void OpenScreenFor(Renderer screen) {
            var w = CreateInstance<DomeMeshLightVolumeWizard>();
            w._screenMode = true;
            w.titleContent = new GUIContent("Screen Mesh Light");
            w.minSize = new Vector2(415, 425);
            w.SelectScreen(screen);
            w.ShowUtility();
        }

        internal void SelectScreen(Renderer screen) {
            _screenMode = true;
            _domeRenderer = screen;
            _liveAtlas = null;
            _manager = null;
            _status = null;
            _flipSide = false;
            _screenScale = Vector2.one;
            _screenOffset = Vector2.zero;
            if (!screen) return;
            var managers = ScreenManagers();
            if (managers.Length == 1) _manager = managers[0];
            foreach (var mat in screen.sharedMaterials) {
                if (!mat) continue;
                foreach (var property in mat.GetTexturePropertyNames()) {
                    var tex = mat.GetTexture(property);
                    if (!(tex is RenderTexture) || tex.dimension != TextureDimension.Tex2D || !EditorUtility.IsPersistent(tex)) continue;
                    _liveAtlas = tex;
                    _screenScale = mat.GetTextureScale(property);
                    _screenOffset = mat.GetTextureOffset(property);
                    if (property == "_MainTex") return;
                }
                if (_liveAtlas) return;
            }
        }

        private LightVolumeManager[] ScreenManagers() {
            return _domeRenderer.gameObject.scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<LightVolumeManager>(true)).ToArray();
        }

        private string ScreenError() {
            if (!_domeRenderer || !LightVolumeSceneSetup.IsMainStageSceneObject(_domeRenderer.gameObject))
                return "Select a screen renderer in a loaded scene.";
            if (!(_domeRenderer is MeshRenderer)) return "Use a stationary Mesh Renderer with a Mesh Filter.";
            if (!TryResolveMesh(_domeRenderer, out Mesh mesh, out _, out string error)) return error;
            if (mesh.subMeshCount == 0 || Enumerable.Range(0,mesh.subMeshCount).Any(i => mesh.GetTopology(i) != MeshTopology.Triangles))
                return "Use a triangle mesh with UV0.";
            if (!_liveAtlas || _liveAtlas.dimension != TextureDimension.Tex2D || !EditorUtility.IsPersistent(_liveAtlas))
                return "Drag the video player's Render Texture asset into Screen Texture.";
            if (ScreenManagers().Length > 1) return "Use one Light Volume Manager in this scene.";
            if (!_domeRenderer.gameObject.scene.isLoaded || string.IsNullOrEmpty(_domeRenderer.gameObject.scene.path))
                return "Save the scene before installing.";
            return null;
        }

        private void DrawScreen() {
            EditorGUILayout.LabelField("Screen Mesh Light", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Select the surface that displays the video. Its mesh and UV0 define where each color lights the room.", MessageType.Info);
            var next = EditorGUILayout.ObjectField("Screen Mesh", _domeRenderer, typeof(MeshRenderer), true) as Renderer;
            if (next != _domeRenderer) SelectScreen(next);
            _liveAtlas = EditorGUILayout.ObjectField("Screen Texture", _liveAtlas, typeof(Texture), false) as Texture;
            _screenScale = EditorGUILayout.Vector2Field("Tiling", _screenScale);
            _screenOffset = EditorGUILayout.Vector2Field("Offset", _screenOffset);
            _flipSide = EditorGUILayout.Toggle("Flip lit side", _flipSide);
            _intensity = EditorGUILayout.Slider("Intensity", _intensity, 0f, 8f);
            string error = ScreenError();
            if (error != null) EditorGUILayout.HelpBox(error, MessageType.Warning);
            else {
                var managers = ScreenManagers();
                _manager = managers.FirstOrDefault();
                EditorGUILayout.LabelField("Manager", _manager ? _manager.name : "Create in screen scene");
                if (_manager && _manager.DynamicMeshLightTexture0)
                    EditorGUILayout.HelpBox("This manager already has a mesh light. Rebuilding replaces its current live input.", MessageType.Warning);
            }
            if (!string.IsNullOrEmpty(_status)) EditorGUILayout.HelpBox(_status, MessageType.Info);
            using (new EditorGUI.DisabledScope(error != null || EditorApplication.isPlayingOrWillChangePlaymode)) {
                if (GUILayout.Button("Set Up Screen Mesh Light", GUILayout.Height(34))) {
                    if (_manager && _manager.DynamicMeshLightTexture0 &&
                        !EditorUtility.DisplayDialog("Replace mesh light?", "Switch this manager to the selected screen? Existing generated assets will remain on disk.", "Replace", "Cancel")) return;
                    _status = InstallScreen() ? "Ready. Save the scene, play the video and check a nearby compatible material." : "Setup failed. Check the Console and the screen mesh.";
                }
            }
        }

        internal bool InstallScreen() {
            if (ScreenError() != null || EditorApplication.isPlayingOrWillChangePlaymode) return false;
            _manager = ScreenManagers().FirstOrDefault();
#if UDONSHARP
            // A fresh SDK import can still be compiling the manager's backing program.
            if (!_manager) UdonSharp.Compiler.UdonSharpCompilerV1.CompileSync();
#endif
            _disableExistingLights = false;
            _splitSections = true;
            _performanceMode = true;
            _centerMode = 1;
            _outputFolder = "Assets/ScreenMeshLight";
            var mesh = _domeRenderer.GetComponent<MeshFilter>().sharedMesh;
            var vertices = mesh.vertices;
            var triangles = mesh.triangles;
            var matrix = _domeRenderer.localToWorldMatrix;
            Vector3 normal = Vector3.zero;
            for (int i = 0; i < triangles.Length; i += 3) {
                var a = vertices[triangles[i]];
                normal += Vector3.Cross(matrix.MultiplyVector(vertices[triangles[i+1]] - a),
                    matrix.MultiplyVector(vertices[triangles[i+2]] - a));
            }
            if (normal.sqrMagnitude < 1e-12f) {
                Debug.LogError("No consistent screen front. Use a single-sided screen mesh, or the advanced dome wizard for a closed surface.");
                return false;
            }
            _centerOffset = normal.normalized * (_flipSide ? -1f : 1f) * Mathf.Clamp(_domeRenderer.bounds.extents.magnitude * .35f, .1f, 2f);
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Set Up Screen Mesh Light");
            try { return CreateRealtimeMeshLight(false); }
            finally { Undo.CollapseUndoOperations(group); }
        }
    }
}
