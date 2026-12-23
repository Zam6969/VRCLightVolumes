using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditorInternal;

namespace VRCLightVolumes {
    [CanEditMultipleObjects]
    [CustomEditor(typeof(PointLightVolumeInstance))]
    public partial class PointLightVolumeEditor : UnityEditor.Editor {
        private const string DebugFoldoutSessionKey = "VRCLightVolumes.PointLightVolumeEditor.DebugFoldout";
        private PointLightVolumeInstance PointLightVolume;
        private UnityEngine.Object[] _sceneTargets;

        private static readonly GUIContent _bakeShadowsButtonContent = new GUIContent("Bake Shadows", "Bake shadows for selected lights with Shadows enabled.");
        private static readonly GUIContent _clearShadowsButtonContent = new GUIContent("Clear Shadows", "Clear selected lights' shadow maps. Keep the saved assets.");
        private static readonly GUIContent _automaticFarClipSuffixContent = new GUIContent("(Auto)");
        private static readonly GUIContent _zeroFarClipContent = new GUIContent("0 ");
        private static readonly GUIContent _emptyContent = GUIContent.none;
        private static readonly string _textureMaterialHint = "None (Texture/Material)";
        private static readonly string _cubemapMaterialHint = "None (Texture/Material)";
        private static readonly string _projectionSourceObjectPickerFilter = "t:Texture t:Material";
        private static readonly string[] _lightTypeNames = { "Point Light", "Spot Light", "Area Light" };
        private static readonly string[] _projectionNames = { "Parametric", "LUT", "Custom" };
        private readonly string[] _shadowBakeResolutionNames = { "Manager", "16 x 16", "32 x 32", "64 x 64", "128 x 128", "256 x 256", "512 x 512", "1024 x 1024", "2048 x 2048" };
        private static readonly int[] _shadowBakeResolutionValues = { 0, 16, 32, 64, 128, 256, 512, 1024, 2048 };
        private static readonly string[] _bakeInGameQualityNames = { "Low", "Medium", "High" };
        private const float ObjectSelectorButtonWidth = 19f;
        private const float InspectorSectionSpacing = 10f;
        private const float ShadowGroupSpacing = 6f;
        private const float ShadowButtonSpacing = 6f;
        private const float ShapePickerSize = 48f;
        private const float ShapePickerRectangleWidth = 42f;
        private const float ShapePickerSpacing = 6f;
        private const int AreaLightEquilateralShape = 5;
        private const float AreaCookiePreviewAspect = 1920f / 1080f;
        private const float AreaCookiePreviewMinHeight = 96f;
        private const float AreaCookiePreviewMaxHeight = 280f;
        private const float AreaCookiePreviewMaxZoom = 16f;
        private const float AreaCookieCropMinSize = 0.001f;
        private const float AreaCookieCropMinPreviewPixels = 1f;
        private const int AreaCookieCustomTriangleShape = 5;
        private const float AreaCookieTrianglePointRadius = 4f;
        private const string FarClipControlName = "VRCLightVolumes.PointLightVolumeEditor.FarClip";
        private const string AutomaticFarClipText = "0 (Auto)";
        private static readonly Color _shadowClipVisibleColor = new Color(0.2f, 0.65f, 1f, 0.75f);
        private static readonly Color _shadowClipHiddenColor = new Color(0.2f, 0.65f, 1f, 0.18f);
        private static readonly Color _areaCookiePreviewBackgroundColor = new Color(0.04f, 0.04f, 0.04f, 1f);
        private static readonly Color _areaCookiePreviewBorderColor = new Color(0f, 0f, 0f, 0.65f);
        private static readonly Color _areaCookieCropFillColor = new Color(1f, 0.84f, 0.12f, 0.16f);
        private static readonly Color _areaCookieCropBorderColor = new Color(1f, 0.84f, 0.12f, 0.95f);
        private static readonly Color _shapePickerFillColor = new Color(1f, 0.84f, 0.12f, 0.28f);
        private static readonly Color _shapePickerHoverColor = new Color(1f, 1f, 1f, 0.12f);
        private static readonly Color _shapePickerBorderColor = new Color(0f, 0f, 0f, 0.55f);
        private static readonly Color _shapePickerGuideColor = new Color(1f, 1f, 1f, 0.22f);
        private static GUIStyle _projectionSourceHintStyle;
        private Vector2 _areaCookieCropDragStart;
        private readonly Vector2[] _areaCookieTrianglePickPoints = new Vector2[3];
        private int _areaCookieTrianglePickCount;
        private bool _isDraggingAreaCookieCrop;
        private bool _isPickingAreaCookieTriangle;
        private bool _isEditingAreaLightCorners;
        private bool _isPanningAreaCookiePreview;
        private float _areaCookiePreviewZoom = 1f;
        private Vector2 _areaCookiePreviewCenter = new Vector2(0.5f, 0.5f);
        private Vector2 _areaCookiePreviewPanPosition;
        private bool _areaCookieCropHasDragged;
        private bool _debugExpanded;

        // Caches the inspected light and restores its live debug foldout state.
        private void OnEnable() {
            PointLightVolume = target as PointLightVolumeInstance;
            _sceneTargets = targets;
            _debugExpanded = SessionState.GetBool(DebugFoldoutSessionKey, false);
            Undo.undoRedoPerformed += OnUndoRedoPerformed;
            SceneView.duringSceneGui += DrawSceneGUI;
        }

        // Removes this Inspector's callbacks and restores the transform tool.
        private void OnDisable() {
            Undo.undoRedoPerformed -= OnUndoRedoPerformed;
            SceneView.duringSceneGui -= DrawSceneGUI;
            _sceneTargets = null;
            SetLightEditMode(false);
        }

        // Draws type-specific authoring controls and synchronizes explicit changes.
        public override void OnInspectorGUI() {
            LightVolumeManagerEditorBackend.SynchronizeRuntimeInspectorGraphsFromUdon(targets);
            serializedObject.Update();
            int undoGroup = Undo.GetCurrentGroup();
            SerializedProperty lightTypeProperty = serializedObject.FindProperty("LightType");
            SerializedProperty projectionProperty = serializedObject.FindProperty("Projection");
            int lightType = Mathf.Clamp(lightTypeProperty.intValue, 0, 2);
            int projection = Mathf.Clamp(projectionProperty.intValue, 0, 2);
            DrawLightEditToolbar();
            DrawSectionHeader("Light", false);
            bool lightTypeChanged = DrawPopup(lightTypeProperty, "Type", _lightTypeNames);
            lightType = Mathf.Clamp(lightTypeProperty.intValue, 0, 2);
            DrawProperty("IsDynamic", "Dynamic");
            DrawProperty("Color");
            DrawProperty("Intensity");
            DrawProperty("ShadingStrength");
            DrawProperty("BakeIntoProbes");

            DrawSectionHeader("Projection", true);
            if (lightType != 2) {
                DrawPopup(projectionProperty, null, _projectionNames);
                projection = Mathf.Clamp(projectionProperty.intValue, 0, 2);
                if (projection == 1) DrawProperty("Range");
                else DrawProperty("LightSourceSize");
            }
            if (lightType == 1) DrawAngleDegrees();
            if (lightType == 1 && projection == 0) EditorGUILayout.Slider(serializedObject.FindProperty("Falloff"), 0f, 1f);
            if (lightType == 1 && projection == 2) {
                SerializedProperty aspectProperty = serializedObject.FindProperty("SpotCookieAspect");
                EditorGUI.BeginChangeCheck();
                EditorGUILayout.PropertyField(aspectProperty, true);
                if (EditorGUI.EndChangeCheck()) aspectProperty.floatValue = Mathf.Max(1f, aspectProperty.floatValue);
            }
            DrawActiveProjectionSourceField(lightType, projection);

            DrawSectionHeader("Shadows", true);
            SerializedProperty shadowsProperty = serializedObject.FindProperty("Shadows");
            EditorGUILayout.PropertyField(shadowsProperty, GetPropertyContent(shadowsProperty, "Enabled"));
            bool drawShadowFields = shadowsProperty.hasMultipleDifferentValues || shadowsProperty.boolValue;
            bool propertiesChanged = serializedObject.ApplyModifiedProperties();

            if (drawShadowFields) {
                DrawProperty("WorldSpaceShadows", "Use World Space");
                GUILayout.Space(ShadowGroupSpacing);
                DrawLayerMask();
                DrawProperty("ExclusionMask", "Excluded Renderers");
                if (lightType == 1) DrawProperty("ForceCubemapShadows");

                GUILayout.Space(ShadowGroupSpacing);
                DrawProperty("Bias");
                DrawProperty("NearClip", "Near Plane");
                DrawFarClip();
                DrawProperty("DebugClipPlanes");

                GUILayout.Space(ShadowGroupSpacing);
                DrawProperty("Blur");
                DrawProperty("ContactHardening");
                DrawProperty("RuntimeShadowSphericalBlur", "Spherical Blur");

                GUILayout.Space(ShadowGroupSpacing);
                DrawProperty("BakeInGame");
                SerializedProperty qualityProperty = serializedObject.FindProperty("RuntimeShadowBlurSamplePreset");
                DrawPopup(qualityProperty, "Quality", _bakeInGameQualityNames);

                GUILayout.Space(ShadowGroupSpacing);
                DrawTextureMaterialField("ShadowMap", _cubemapMaterialHint, true);
                _shadowBakeResolutionNames[0] = GetManagerShadowResolutionName();
                DrawIntPopup("ShadowBakeResolution", "Resolution", _shadowBakeResolutionNames, _shadowBakeResolutionValues);
                DrawProperty("RebakeShadows");

                SerializedProperty shadowMapProperty = serializedObject.FindProperty("ShadowMap");
                GUILayout.Space(ShadowButtonSpacing);
                using (new EditorGUILayout.HorizontalScope()) {
                    if (GUILayout.Button(_bakeShadowsButtonContent)) {
                        propertiesChanged |= serializedObject.ApplyModifiedProperties();
                        BakeSelectedShadowMaps();
                        serializedObject.Update();
                        shadowMapProperty = serializedObject.FindProperty("ShadowMap");
                    }
                    using (new EditorGUI.DisabledScope(!shadowMapProperty.hasMultipleDifferentValues && shadowMapProperty.objectReferenceValue == null)) {
                        if (GUILayout.Button(_clearShadowsButtonContent)) shadowMapProperty.objectReferenceValue = null;
                    }
                }
            }

            DrawDebugSection();
            propertiesChanged |= serializedObject.ApplyModifiedProperties();
            if (!propertiesChanged) return;

            SyncTargets(true, false, false, lightTypeChanged);
            Undo.CollapseUndoOperations(undoGroup);
        }

        // Draws a bold inspector section title with optional leading spacing.
        private static void DrawSectionHeader(string title, bool addTopSpacing) {
            if (addTopSpacing) GUILayout.Space(InspectorSectionSpacing);
            EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
        }

        // Draws resolved light, projection, shadow and runtime-bake diagnostics.
        private void DrawDebugSection() {
            GUILayout.Space(InspectorSectionSpacing);
            EditorGUI.BeginChangeCheck();
            _debugExpanded = EditorGUILayout.BeginFoldoutHeaderGroup(_debugExpanded, new GUIContent("Debug", "Check the light's current state."));
            if (EditorGUI.EndChangeCheck()) SessionState.SetBool(DebugFoldoutSessionKey, _debugExpanded);

            if (_debugExpanded && PointLightVolume != null) {
                if (!EditorApplication.isPlaying) EditorGUILayout.HelpBox("Enter Play Mode for live values; other fields show the Editor state.", MessageType.Info);
                if (targets.Length > 1) EditorGUILayout.HelpBox("Showing the first selected light.", MessageType.Info);

                LightVolumeDebugGUI.DrawGroupHeader("Registration", false, "The assigned Manager and light priority.");
                LightVolumeDebugGUI.DrawObject(serializedObject, nameof(PointLightVolumeInstance.LightVolumeManager), PointLightVolume.LightVolumeManager, typeof(LightVolumeManager), "Manager");
                LightVolumeDebugGUI.DrawBool("Registered", PointLightVolume.RegisteredWithManagerPreview, "The light is registered with its Manager.");
                LightVolumeDebugGUI.DrawBool("Active", PointLightVolume.IsActive, "The light can contribute lighting.");
                LightVolumeDebugGUI.DrawInt(serializedObject, nameof(PointLightVolumeInstance.RegistryOrder), PointLightVolume.RegistryOrder);
                LightVolumeDebugGUI.DrawFloat(serializedObject, nameof(PointLightVolumeInstance.RegistryWeight), PointLightVolume.RegistryWeight);

                LightVolumeDebugGUI.DrawGroupHeader("Resolved Light Data", true, "The light's position, rotation and range sent to shaders.");
                LightVolumeDebugGUI.DrawVector3(serializedObject, nameof(PointLightVolumeInstance.Position), PointLightVolume.Position);
                if (PointLightVolume.LightType != 2) LightVolumeDebugGUI.DrawVector3(serializedObject, nameof(PointLightVolumeInstance.Direction), PointLightVolume.Direction);
                LightVolumeDebugGUI.DrawQuaternion(serializedObject, nameof(PointLightVolumeInstance.Rotation), PointLightVolume.Rotation);
                LightVolumeDebugGUI.DrawFloat(serializedObject, nameof(PointLightVolumeInstance.SquaredRange), PointLightVolume.SquaredRange);
                LightVolumeDebugGUI.DrawFloat(serializedObject, nameof(PointLightVolumeInstance.SquaredScale), PointLightVolume.SquaredScale);
                LightVolumeDebugGUI.DrawBool("Range Dirty", PointLightVolume.IsRangeDirty, "The light's range needs an update.");

                LightVolumeDebugGUI.DrawGroupHeader("Resolved Projection", true, "The texture or material used for this light's projection.");
                LightVolumeDebugGUI.DrawText(serializedObject, nameof(PointLightVolumeInstance.ProjectionMode), GetProjectionModeName(PointLightVolume.ProjectionMode));
                LightVolumeDebugGUI.DrawObject(serializedObject, nameof(PointLightVolumeInstance.CustomTexture), PointLightVolume.CustomTexture, typeof(Texture), "Texture");
                LightVolumeDebugGUI.DrawObject(serializedObject, nameof(PointLightVolumeInstance.CustomTextureMaterial), PointLightVolume.CustomTextureMaterial, typeof(Material), "Material");
                LightVolumeDebugGUI.DrawBool(serializedObject, nameof(PointLightVolumeInstance.AutoUpdateCustomTexture), PointLightVolume.AutoUpdateCustomTexture, "Dynamic Source");

                if (PointLightVolume.LightType == 2) {
                    LightVolumeDebugGUI.DrawGroupHeader("Area Cookie", true, "The cookie's average color and update status.");
                    LightVolumeDebugGUI.DrawText("Fallback Color", "#" + ColorUtility.ToHtmlStringRGBA(PointLightVolume.AreaLightFallbackColor), "The cookie's average color.");
                    LightVolumeDebugGUI.DrawFloat("Mirror", PointLightVolume.AreaCookieMirror, "Shows whether the cookie is mirrored.");
                    LightVolumeDebugGUI.DrawInt("Average Custom ID", PointLightVolume.AreaCookieAverageCustomId, "The cookie source used to calculate its average color.");
                    LightVolumeDebugGUI.DrawBool("Readback Pending", PointLightVolume.AreaCookieAverageReadbackPending, "Waiting for the cookie's average color.");
                    LightVolumeDebugGUI.DrawBool("Readback Dirty", PointLightVolume.AreaCookieAverageReadbackDirty, "The cookie's average color needs an update.");
                }

                if (PointLightVolume.Shadows) {
                    LightVolumeDebugGUI.DrawGroupHeader("Resolved Shadows", true, "The shadow source and its bake position and rotation.");
                    LightVolumeDebugGUI.DrawObject(serializedObject, nameof(PointLightVolumeInstance.ShadowMapTexture), PointLightVolume.ShadowMapTexture, typeof(Texture), "Texture");
                    LightVolumeDebugGUI.DrawObject(serializedObject, nameof(PointLightVolumeInstance.ShadowMapMaterial), PointLightVolume.ShadowMapMaterial, typeof(Material), "Material");
                    LightVolumeDebugGUI.DrawFloat(serializedObject, nameof(PointLightVolumeInstance.ShadowMapID), PointLightVolume.ShadowMapID);
                    LightVolumeDebugGUI.DrawBool("Uses Cubemap", PointLightVolume.ShadowMapUsesCubemap, "The shadow uses all six cubemap faces.");
                    LightVolumeDebugGUI.DrawBool("Cubemap Source", PointLightVolume.ShadowMapTextureIsCubemap, "The shadow source is a cubemap.");
                    LightVolumeDebugGUI.DrawBool("Depth Slices", PointLightVolume.ShadowMapTextureHasDepthSlices, "The source texture contains array slices.");
                    LightVolumeDebugGUI.DrawBool(serializedObject, nameof(PointLightVolumeInstance.AutoUpdateShadowMap), PointLightVolume.AutoUpdateShadowMap, "Dynamic Source");
                    LightVolumeDebugGUI.DrawFloat("Baked Far Clip", PointLightVolume.BakedFarClip, "The far plane used for this shadow bake.");
                    LightVolumeDebugGUI.DrawVector3(serializedObject, nameof(PointLightVolumeInstance.ShadowBakePosition), PointLightVolume.ShadowBakePosition, "Bake Position");
                    LightVolumeDebugGUI.DrawQuaternion(serializedObject, nameof(PointLightVolumeInstance.ShadowBakeRotation), PointLightVolume.ShadowBakeRotation, "Bake Rotation");
                }

                if (PointLightVolume.BakeInGame || PointLightVolume.RuntimeShadowDirectOutput || PointLightVolume.RuntimeShadowTexturePreview != null) {
                    LightVolumeDebugGUI.DrawGroupHeader("Runtime Shadow Baking", true, "The status of in-game shadow bakes.");
                    LightVolumeDebugGUI.DrawBool("Source Ready", PointLightVolume.RuntimeShadowSourceInitializedPreview, "The shadow source is ready.");
                    LightVolumeDebugGUI.DrawBool("Direct Output", PointLightVolume.RuntimeShadowDirectOutput, "Realtime shadows update the atlas directly.");
                    LightVolumeDebugGUI.DrawFloat("Receiver Near Plane", PointLightVolume.RuntimeShadowReceiverNearClipPreview, "The near plane used to read the shadow.");
                    LightVolumeDebugGUI.DrawFloat("Receiver Far Plane", PointLightVolume.RuntimeShadowReceiverFarClipPreview, "The far plane used to read the shadow.");
                    LightVolumeDebugGUI.DrawObject("Depth Texture", PointLightVolume.RuntimeShadowDepthTexturePreview, typeof(RenderTexture), "Depth captured by the shadow camera.");
                    LightVolumeDebugGUI.DrawObject("Source Texture", PointLightVolume.RuntimeShadowTexturePreview, typeof(RenderTexture), "Shadow source for atlas updates. Empty with Direct Output.");
                    LightVolumeDebugGUI.DrawObject("Depth Material", PointLightVolume.RuntimeShadowDepthEncodeMaterial, typeof(Material), "Converts camera depth into shadow data.");
                    LightVolumeDebugGUI.DrawObject("Blur Material", PointLightVolume.RuntimeShadowBlurMaterial, typeof(Material), "Softens the baked shadows.");
                }
            }
            EditorGUILayout.EndFoldoutHeaderGroup();
        }

        // Converts a packed runtime projection mode to a readable inspector label.
        private static string GetProjectionModeName(int value) {
            if (value == 1) return "LUT";
            if (value == 2) return "Custom";
            return "Parametric";
        }

        // Draws a serialized field while preserving its field-level tooltip.
        private void DrawProperty(string propertyName, string label = null) {
            SerializedProperty property = serializedObject.FindProperty(propertyName);
            if (label == null) EditorGUILayout.PropertyField(property, true);
            else EditorGUILayout.PropertyField(property, GetPropertyContent(property, label), true);
        }

        // Builds custom labels while keeping the serialized field's TooltipAttribute as the single tooltip source.
        private static GUIContent GetPropertyContent(SerializedProperty property, string label = null) {
            return EditorGUIUtility.TrTextContent(label ?? property.displayName, property.tooltip);
        }

        // Keeps the far plane numeric while making its automatic zero state explicit.
        private void DrawFarClip() {
            SerializedProperty property = serializedObject.FindProperty("FarClip");
            GUIContent label = GetPropertyContent(property, "Far Plane");
            Rect position = EditorGUILayout.GetControlRect();
            string controlName = FarClipControlName + serializedObject.targetObject.GetInstanceID();

            EditorGUI.BeginProperty(position, label, property);
            EditorGUI.showMixedValue = property.hasMultipleDifferentValues;
            GUI.SetNextControlName(controlName);
            EditorGUI.BeginChangeCheck();
            float value = EditorGUI.FloatField(position, label, property.floatValue);
            if (EditorGUI.EndChangeCheck()) property.floatValue = Mathf.Max(0f, value);

            string displayText = GetFarClipDisplayText(property.floatValue);
            if (!property.hasMultipleDifferentValues && displayText != null && GUI.GetNameOfFocusedControl() != controlName) {
                // FloatField already drew the zero and its correctly aligned frame. Add only the
                // transparent suffix so the custom hint cannot shift or redraw that frame.
                float zeroTextWidth = EditorStyles.numberField.CalcSize(_zeroFarClipContent).x - EditorStyles.numberField.padding.horizontal;
                Rect suffixPosition = position;
                suffixPosition.xMin += EditorGUIUtility.labelWidth + EditorStyles.numberField.padding.left + Mathf.Max(0f, zeroTextWidth);
                GUI.Label(suffixPosition, _automaticFarClipSuffixContent, EditorStyles.label);
            }
            EditorGUI.showMixedValue = false;
            EditorGUI.EndProperty();
        }

        // Returns the idle field text for the automatic far-plane sentinel.
        internal static string GetFarClipDisplayText(float value) {
            return value == 0f ? AutomaticFarClipText : null;
        }

        // Draws an integer-backed popup with correct mixed-selection handling.
        private static bool DrawPopup(SerializedProperty property, string label, string[] names) {
            int value = Mathf.Clamp(property.intValue, 0, names.Length - 1);
            bool changed = false;
            if (!property.hasMultipleDifferentValues && property.intValue != value) {
                property.intValue = value;
                changed = true;
            }
            EditorGUI.showMixedValue = property.hasMultipleDifferentValues;
            EditorGUI.BeginChangeCheck();
            value = EditorGUILayout.Popup(GetPropertyContent(property, label), value, names);
            if (EditorGUI.EndChangeCheck()) {
                property.intValue = value;
                changed = true;
            }
            EditorGUI.showMixedValue = false;
            return changed;
        }

        // Draws an integer popup whose serialized values are not zero-based indices.
        private void DrawIntPopup(string propertyName, string label, string[] names, int[] values) {
            SerializedProperty property = serializedObject.FindProperty(propertyName);
            Rect rect = EditorGUILayout.GetControlRect();
            Rect popupRect = EditorGUI.PrefixLabel(rect, GetPropertyContent(property, label));
            EditorGUI.showMixedValue = property.hasMultipleDifferentValues;
            EditorGUI.BeginChangeCheck();
            int value = EditorGUI.IntPopup(popupRect, property.intValue, names, values);
            if (EditorGUI.EndChangeCheck()) property.intValue = value;
            EditorGUI.showMixedValue = false;
        }

        // Draws a visual rectangle/corner-triangle picker for Area Light and crop shapes.
        private void DrawShapePicker(SerializedProperty property, GUIContent label, bool allowEquilateral = false) {
            Rect rowRect = EditorGUILayout.GetControlRect(false, ShapePickerSize);
            EditorGUI.BeginProperty(rowRect, label, property);
            Rect fieldRect = EditorGUI.PrefixLabel(rowRect, label);
            float minimumWidth = ShapePickerRectangleWidth + ShapePickerSpacing + ShapePickerSize + (allowEquilateral ? ShapePickerSpacing + ShapePickerSize : 0f);
            float availableWidth = Mathf.Max(fieldRect.width, minimumWidth);
            Rect rectangleRect = new Rect(fieldRect.x, rowRect.y, Mathf.Min(ShapePickerRectangleWidth, availableWidth), ShapePickerSize);
            Rect cornerRect = new Rect(rectangleRect.xMax + ShapePickerSpacing, rowRect.y, ShapePickerSize, ShapePickerSize);
            Rect equilateralRect = allowEquilateral ? new Rect(cornerRect.xMax + ShapePickerSpacing, rowRect.y, ShapePickerSize, ShapePickerSize) : Rect.zero;
            if (cornerRect.xMax > fieldRect.xMax) {
                cornerRect.x = Mathf.Max(fieldRect.x, fieldRect.xMax - ShapePickerSize);
                rectangleRect.x = Mathf.Max(fieldRect.x, cornerRect.x - ShapePickerSpacing - ShapePickerRectangleWidth);
                equilateralRect = Rect.zero;
            } else if (allowEquilateral && equilateralRect.xMax > fieldRect.xMax) {
                equilateralRect.x = Mathf.Max(fieldRect.x, fieldRect.xMax - ShapePickerSize);
                cornerRect.x = Mathf.Max(fieldRect.x, equilateralRect.x - ShapePickerSpacing - ShapePickerSize);
                rectangleRect.x = Mathf.Max(fieldRect.x, cornerRect.x - ShapePickerSpacing - ShapePickerRectangleWidth);
            }

            HandleShapePickerInput(rectangleRect, cornerRect, equilateralRect, property, allowEquilateral);
            if (Event.current.type == EventType.Repaint) {
                int selectedShape = property.hasMultipleDifferentValues ? -1 : property.intValue;
                int maxShape = allowEquilateral ? AreaLightEquilateralShape : 4;
                DrawShapePickerVisuals(rectangleRect, cornerRect, equilateralRect, selectedShape > maxShape ? -1 : Mathf.Clamp(selectedShape, 0, maxShape), allowEquilateral);
            }
            EditorGUI.EndProperty();
        }

        // Turns clicks on the visual picker into the serialized shape value.
        private void HandleShapePickerInput(Rect rectangleRect, Rect cornerRect, Rect equilateralRect, SerializedProperty property, bool allowEquilateral) {
            Event currentEvent = Event.current;
            if (currentEvent.type != EventType.MouseDown || currentEvent.button != 0) return;

            int newShape = -1;
            if (rectangleRect.Contains(currentEvent.mousePosition)) newShape = 0;
            else if (cornerRect.Contains(currentEvent.mousePosition)) newShape = GetShapeFromPickerPoint(cornerRect, currentEvent.mousePosition);
            else if (allowEquilateral && equilateralRect.Contains(currentEvent.mousePosition)) newShape = AreaLightEquilateralShape;
            if (newShape < 0) return;

            property.intValue = newShape;
            GUI.changed = true;
            currentEvent.Use();
        }

        // Maps each clicked corner of the picker square to its matching triangle shape.
        private int GetShapeFromPickerPoint(Rect rect, Vector2 point) {
            bool right = point.x >= rect.center.x;
            bool lower = point.y >= rect.center.y;
            if (!right && lower) return 1;
            if (right && lower) return 2;
            if (!right) return 3;
            return 4;
        }

        // Draws the icon-only shape picker.
        private void DrawShapePickerVisuals(Rect rectangleRect, Rect cornerRect, Rect equilateralRect, int selectedShape, bool allowEquilateral) {
            Vector2 mousePosition = Event.current.mousePosition;
            int hoverShape = rectangleRect.Contains(mousePosition) ? 0 : cornerRect.Contains(mousePosition) ? GetShapeFromPickerPoint(cornerRect, mousePosition) : allowEquilateral && equilateralRect.Contains(mousePosition) ? AreaLightEquilateralShape : -1;

            DrawShapePickerFrame(rectangleRect, selectedShape == 0, hoverShape == 0);
            Rect rectangleIcon = new Rect(rectangleRect.x + 9f, rectangleRect.y + 13f, rectangleRect.width - 18f, rectangleRect.height - 26f);
            EditorGUI.DrawRect(rectangleIcon, selectedShape == 0 ? _shapePickerFillColor : new Color(1f, 1f, 1f, 0.08f));
            DrawRectOutline(rectangleIcon, _shapePickerGuideColor, 1f);

            DrawShapePickerFrame(cornerRect, selectedShape > 0, hoverShape > 0);
            Handles.BeginGUI();
            if (selectedShape > 0 && selectedShape < AreaLightEquilateralShape) {
                Handles.color = _shapePickerFillColor;
                Handles.DrawAAConvexPolygon(GetAreaCookieShapeOverlayPoints(cornerRect, selectedShape, 0f));
            }
            if (hoverShape > 0 && hoverShape < AreaLightEquilateralShape && hoverShape != selectedShape) {
                Handles.color = _shapePickerHoverColor;
                Handles.DrawAAConvexPolygon(GetAreaCookieShapeOverlayPoints(cornerRect, hoverShape, 0f));
            }
            Handles.color = _shapePickerGuideColor;
            Handles.DrawAAPolyLine(1f, new Vector3(cornerRect.xMin, cornerRect.yMax, 0f), new Vector3(cornerRect.center.x, cornerRect.center.y, 0f), new Vector3(cornerRect.xMax, cornerRect.yMin, 0f));
            Handles.DrawAAPolyLine(1f, new Vector3(cornerRect.xMin, cornerRect.yMin, 0f), new Vector3(cornerRect.center.x, cornerRect.center.y, 0f), new Vector3(cornerRect.xMax, cornerRect.yMax, 0f));
            if (selectedShape > 0 && selectedShape < AreaLightEquilateralShape) {
                Handles.color = _areaCookieCropBorderColor;
                Handles.DrawAAPolyLine(2f, CloseAreaCookiePolygon(GetAreaCookieShapeOverlayPoints(cornerRect, selectedShape, 0f)));
            }
            if (allowEquilateral && equilateralRect.width > 0f) {
                DrawShapePickerFrame(equilateralRect, selectedShape == AreaLightEquilateralShape, hoverShape == AreaLightEquilateralShape);
                if (selectedShape == AreaLightEquilateralShape) {
                    Handles.color = _shapePickerFillColor;
                    Handles.DrawAAConvexPolygon(GetAreaLightEquilateralOverlayPoints(equilateralRect));
                }
                if (hoverShape == AreaLightEquilateralShape && hoverShape != selectedShape) {
                    Handles.color = _shapePickerHoverColor;
                    Handles.DrawAAConvexPolygon(GetAreaLightEquilateralOverlayPoints(equilateralRect));
                }
                Handles.color = _shapePickerGuideColor;
                Handles.DrawAAPolyLine(1f, CloseAreaCookiePolygon(GetAreaLightEquilateralOverlayPoints(equilateralRect)));
                if (selectedShape == AreaLightEquilateralShape) {
                    Handles.color = _areaCookieCropBorderColor;
                    Handles.DrawAAPolyLine(2f, CloseAreaCookiePolygon(GetAreaLightEquilateralOverlayPoints(equilateralRect)));
                }
            }
            Handles.EndGUI();
        }

        // Returns a centered equal-sided triangle fitted inside the given GUI square.
        private Vector3[] GetAreaLightEquilateralOverlayPoints(Rect rect) {
            float side = Mathf.Max(Mathf.Min(rect.width - 12f, (rect.height - 12f) * 1.1547005f), 1f);
            float triHeight = side * 0.8660254f;
            float centerX = rect.center.x;
            float centerY = rect.center.y;
            return new[] {
                new Vector3(centerX, centerY - triHeight * 0.5f, 0f),
                new Vector3(centerX + side * 0.5f, centerY + triHeight * 0.5f, 0f),
                new Vector3(centerX - side * 0.5f, centerY + triHeight * 0.5f, 0f)
            };
        }

        // Draws the shared selectable picker frame.
        private void DrawShapePickerFrame(Rect rect, bool selected, bool hovered) {
            Color background = selected ? new Color(1f, 0.84f, 0.12f, 0.10f) : hovered ? _shapePickerHoverColor : new Color(1f, 1f, 1f, 0.04f);
            EditorGUI.DrawRect(rect, background);
            DrawRectOutline(rect, selected ? _areaCookieCropBorderColor : _shapePickerBorderColor, selected ? 2f : 1f);
        }

        // Returns the current Manager shadow resolution, or the base label before assignment.
        private string GetManagerShadowResolutionName() {
            LightVolumeManager manager = PointLightVolume != null ? PointLightVolume.LightVolumeManager : null;
            if (manager == null) return "Manager";
            int resolution = manager.ShadowTexturesWidth;
            return $"Manager - {resolution} x {resolution}";
        }

        // Presents the runtime half-angle radians field as a full cone angle in degrees.
        private void DrawAngleDegrees() {
            SerializedProperty angleProperty = serializedObject.FindProperty("Angle");
            float angleDegrees = angleProperty.floatValue * Mathf.Rad2Deg * 2f;
            EditorGUI.showMixedValue = angleProperty.hasMultipleDifferentValues;
            EditorGUI.BeginChangeCheck();
            angleDegrees = EditorGUILayout.Slider(GetPropertyContent(angleProperty), angleDegrees, 0.1f, 360f);
            if (EditorGUI.EndChangeCheck()) angleProperty.floatValue = angleDegrees * Mathf.Deg2Rad * 0.5f;
            EditorGUI.showMixedValue = false;
        }

        // Draws the serialized shadow layer mask using Unity's named layers.
        private void DrawLayerMask() {
            SerializedProperty layerMaskProperty = serializedObject.FindProperty("LayerMask");
            EditorGUI.showMixedValue = layerMaskProperty.hasMultipleDifferentValues;
            EditorGUI.BeginChangeCheck();
            int value = EditorGUILayout.MaskField(GetPropertyContent(layerMaskProperty), layerMaskProperty.intValue, InternalEditorUtility.layers);
            if (EditorGUI.EndChangeCheck()) layerMaskProperty.intValue = value;
            EditorGUI.showMixedValue = false;
        }

        // Bakes selected lights and rebuilds the primary Manager's shadow array once.
        private void BakeSelectedShadowMaps() {
            LightVolumeManager manager = LightVolumeManagerEditorBackend.GetPrimaryManager();
            bool rebuildShadowTextures = false;
            bool synchronized = false;
            for (int i = 0; i < targets.Length; i++) {
                PointLightVolumeInstance pointLightVolume = targets[i] as PointLightVolumeInstance;
                if (pointLightVolume == null || !pointLightVolume.Shadows) continue;
                PointLightVolumeEditorUtility.Sync(pointLightVolume, false, false);
                if (manager != null && pointLightVolume.LightVolumeManager == manager) synchronized = true;
                if (Application.isPlaying) {
                    LightVolumeManagerEditorBackend.QueueRuntimeShadowBake(pointLightVolume);
                    continue;
                }
                if (!PointLightShadowBaker.BakeShadowMap(pointLightVolume, $"| {pointLightVolume.gameObject.name} ({i + 1}/{targets.Length})", false)) continue;
                PointLightVolumeEditorUtility.Sync(pointLightVolume, false, false);
                if (manager != null && pointLightVolume.LightVolumeManager == manager) rebuildShadowTextures = true;
            }
            if (Application.isPlaying) return;
            if (rebuildShadowTextures) LightVolumeManagerEditorBackend.ReinitializeShadowTextures(manager);
            else if (synchronized) LightVolumeManagerEditorBackend.RefreshManagerOnce(manager, true);
            if (synchronized) LightVolumeEditorUpdater.QueueManagerRecovery();
        }

        // Applies all selected proxies first, then rebuilds each shared array at most once.
        private void SyncTargets(bool recordUndo, bool reinitializeTextures = false, bool refreshRuntimeImmediately = true, bool forceCustomTexturesChanged = false) {
            LightVolumeManager manager = LightVolumeManagerEditorBackend.GetPrimaryManager();
            int managerChanges = 0;
            bool refreshManager = false;
            for (int i = 0; i < targets.Length; i++) {
                PointLightVolumeInstance pointLightVolume = targets[i] as PointLightVolumeInstance;
                if (pointLightVolume == null) continue;
                int changes = PointLightVolumeEditorUtility.Sync(pointLightVolume, recordUndo, false, forceCustomTexturesChanged);
                if (reinitializeTextures) changes |= PointLightVolumeEditorUtility.CustomTexturesChanged | PointLightVolumeEditorUtility.ShadowTexturesChanged;
                if (manager == null || pointLightVolume.LightVolumeManager != manager) continue;
                refreshManager = true;
                managerChanges |= changes;
            }

            if (managerChanges != 0) {
                if (recordUndo) Undo.RecordObject(manager, "Sync Point Light Volume Textures");
                LightVolumeManagerEditorBackend.ReinitializeTextures(manager, (managerChanges & PointLightVolumeEditorUtility.CustomTexturesChanged) != 0, (managerChanges & PointLightVolumeEditorUtility.ShadowTexturesChanged) != 0);
            } else if (refreshManager) {
                LightVolumeManagerEditorBackend.RefreshManagerOnce(manager, refreshRuntimeImmediately);
            }
        }

        // Rebuilds derived data and both texture arrays after an Undo or Redo operation.
        private void OnUndoRedoPerformed() {
            // Undo also restores hidden derived source fields, which makes ordinary source-change detection intentionally inconclusive. Rebuild both shared arrays once per manager.
            SyncTargets(false, true, false);
            Repaint();
        }

        // Draws only the texture or material source relevant to the selected projection mode.
        private void DrawActiveProjectionSourceField(int lightType, int projection) {
            if (lightType == 2) {
                DrawAreaCookieCropControls();
                return;
            }
            if (projection == 0) return;
            if (projection == 1) DrawTextureMaterialField("FalloffLUT", _textureMaterialHint, false);
            else if (lightType == 0) DrawTextureMaterialField("Cubemap", _cubemapMaterialHint, false);
            else if (lightType == 1) DrawTextureMaterialField("Cookie", _textureMaterialHint, false);
        }

        // Draws the Area Light cookie source, shape selector, normalized crop field and 16:9 visual picker.
        private void DrawAreaCookieCropControls() {
            SerializedProperty areaShapeProperty = serializedObject.FindProperty("AreaLightShape");
            if (areaShapeProperty != null) {
                int previousAreaShape = areaShapeProperty.intValue;
                DrawShapePicker(areaShapeProperty, new GUIContent("Area Shape", areaShapeProperty.tooltip), true);
                if (areaShapeProperty.intValue != previousAreaShape) {
                    serializedObject.FindProperty("AreaLightUseCustomShape").boolValue = false;
                    _isEditingAreaLightCorners = false;
                }
            }
            DrawAreaLightCornerEditControls(areaShapeProperty);
            DrawProperty("AreaLightShapeSpread", "Shape Spread");

            DrawTextureMaterialField("Cookie", _textureMaterialHint, false);

            SerializedProperty previewProperty = serializedObject.FindProperty("AreaCookieCropPreview");
            if (previewProperty != null) EditorGUILayout.PropertyField(previewProperty, new GUIContent("Crop Preview", previewProperty.tooltip));

            SerializedProperty shapeProperty = serializedObject.FindProperty("AreaCookieCropShape");
            if (shapeProperty != null) DrawShapePicker(shapeProperty, new GUIContent("Crop Shape", shapeProperty.tooltip));

            SerializedProperty rotationProperty = serializedObject.FindProperty("AreaCookieCropRotation");
            if (rotationProperty != null) {
                using (new EditorGUILayout.HorizontalScope()) {
                    EditorGUILayout.Slider(rotationProperty, -180f, 180f, new GUIContent("Crop Rotation", rotationProperty.tooltip));
                    if (GUILayout.Button("Reset", GUILayout.Width(48f))) rotationProperty.floatValue = 0f;
                }
                if (!rotationProperty.hasMultipleDifferentValues) rotationProperty.floatValue = GetSafeAreaCookieCropRotation(rotationProperty.floatValue);
            }

            SerializedProperty cropProperty = serializedObject.FindProperty("AreaCookieCrop");
            SerializedProperty triangleAProperty = serializedObject.FindProperty("AreaCookieCropTriangleA");
            SerializedProperty triangleBProperty = serializedObject.FindProperty("AreaCookieCropTriangleB");
            SerializedProperty triangleCProperty = serializedObject.FindProperty("AreaCookieCropTriangleC");
            DrawAreaCookieTrianglePickerButton(shapeProperty);

            using (new EditorGUILayout.HorizontalScope()) {
                EditorGUILayout.PropertyField(cropProperty, new GUIContent("Crop", cropProperty.tooltip));
                if (GUILayout.Button("Full", GUILayout.Width(44f))) cropProperty.vector4Value = new Vector4(0f, 0f, 1f, 1f);
            }

            DrawAreaCookiePreviewZoomControls();

            UnityEngine.Object previewSource = previewProperty != null ? previewProperty.objectReferenceValue : null;
            UnityEngine.Object cookieSource = serializedObject.FindProperty("Cookie").objectReferenceValue;
            DrawAreaCookieCropPreview(cropProperty, shapeProperty, rotationProperty, triangleAProperty, triangleBProperty, triangleCProperty, previewSource, cookieSource);
        }

        private void DrawAreaCookiePreviewZoomControls() {
            using (new EditorGUILayout.HorizontalScope()) {
                float nextZoom = EditorGUILayout.Slider(new GUIContent("Preview Zoom"), _areaCookiePreviewZoom, 1f, AreaCookiePreviewMaxZoom);
                if (!Mathf.Approximately(nextZoom, _areaCookiePreviewZoom)) {
                    _areaCookiePreviewZoom = nextZoom;
                    ClampAreaCookiePreviewCenter();
                    Repaint();
                }
                using (new EditorGUI.DisabledScope(Mathf.Approximately(_areaCookiePreviewZoom, 1f))) {
                    if (GUILayout.Button("Reset", GUILayout.Width(48f))) ResetAreaCookiePreviewView();
                }
            }
        }

        private void DrawAreaLightCornerEditControls(SerializedProperty areaShapeProperty) {
            SerializedProperty customProperty = serializedObject.FindProperty("AreaLightUseCustomShape");
            bool isTriangle = areaShapeProperty != null && !areaShapeProperty.hasMultipleDifferentValues && areaShapeProperty.intValue > 0;
            bool isCustom = customProperty != null && !customProperty.hasMultipleDifferentValues && customProperty.boolValue;
            using (new EditorGUI.DisabledScope(targets.Length != 1 || (!isTriangle && !isCustom))) {
                using (new EditorGUILayout.HorizontalScope()) {
                    GUILayout.Space(EditorGUIUtility.labelWidth);
                    bool nextEditing = GUILayout.Toggle(_isEditingAreaLightCorners, "Edit Corners", EditorStyles.miniButton, GUILayout.Width(110f));
                    if (nextEditing != _isEditingAreaLightCorners) {
                        _isEditingAreaLightCorners = nextEditing;
                        if (nextEditing && !isCustom) InitializeCustomAreaLightTriangle(areaShapeProperty, customProperty);
                        SceneView.RepaintAll();
                    }
                    using (new EditorGUI.DisabledScope(!isCustom)) {
                        if (GUILayout.Button("Reset", EditorStyles.miniButton, GUILayout.Width(48f))) {
                            customProperty.boolValue = false;
                            _isEditingAreaLightCorners = false;
                            SceneView.RepaintAll();
                        }
                    }
                    if (isCustom) GUILayout.Label("Custom", GUILayout.Width(54f));
                }
            }
        }

        private void InitializeCustomAreaLightTriangle(SerializedProperty areaShapeProperty, SerializedProperty customProperty) {
            if (PointLightVolume == null || areaShapeProperty == null || customProperty == null) return;
            Vector4 a;
            Vector4 b;
            Vector4 c;
            GetAreaLightPresetTriangle(areaShapeProperty.intValue, PointLightVolume.transform.lossyScale, out a, out b, out c);
            serializedObject.FindProperty("AreaLightShapeTriangleA").vector4Value = a;
            serializedObject.FindProperty("AreaLightShapeTriangleB").vector4Value = b;
            serializedObject.FindProperty("AreaLightShapeTriangleC").vector4Value = c;
            customProperty.boolValue = true;
        }

        private static void GetAreaLightPresetTriangle(int shape, Vector3 lossyScale, out Vector4 a, out Vector4 b, out Vector4 c) {
            a = new Vector4(-0.5f, -0.5f, 0f, 0f);
            b = new Vector4(0.5f, -0.5f, 0f, 0f);
            c = new Vector4(-0.5f, 0.5f, 0f, 0f);
            if (shape == 2) c = new Vector4(0.5f, 0.5f, 0f, 0f);
            else if (shape == 3) {
                b = new Vector4(-0.5f, 0.5f, 0f, 0f);
                c = new Vector4(0.5f, 0.5f, 0f, 0f);
            } else if (shape == 4) {
                a = new Vector4(0.5f, -0.5f, 0f, 0f);
                b = new Vector4(-0.5f, 0.5f, 0f, 0f);
                c = new Vector4(0.5f, 0.5f, 0f, 0f);
            } else if (shape == AreaLightEquilateralShape) {
                float width = Mathf.Max(Mathf.Abs(lossyScale.x), 0.001f);
                float height = Mathf.Max(Mathf.Abs(lossyScale.y), 0.001f);
                float side = Mathf.Min(width, height * 1.1547005f);
                float halfX = side * 0.5f / width;
                float halfY = side * 0.4330127f / height;
                a = new Vector4(0f, halfY, 0f, 0f);
                b = new Vector4(halfX, -halfY, 0f, 0f);
                c = new Vector4(-halfX, -halfY, 0f, 0f);
            }
        }

        // Draws the triangle-picking command row.
        private void DrawAreaCookieTrianglePickerButton(SerializedProperty shapeProperty) {
            using (new EditorGUILayout.HorizontalScope()) {
                GUILayout.Space(EditorGUIUtility.labelWidth);
                bool nextPicking = GUILayout.Toggle(_isPickingAreaCookieTriangle, "Pick Triangle", EditorStyles.miniButton, GUILayout.Width(110f));
                if (nextPicking != _isPickingAreaCookieTriangle) {
                    _isPickingAreaCookieTriangle = nextPicking;
                    _areaCookieTrianglePickCount = 0;
                    _isDraggingAreaCookieCrop = false;
                    GUIUtility.hotControl = 0;
                    Repaint();
                }
                using (new EditorGUI.DisabledScope(!_isPickingAreaCookieTriangle)) {
                    GUILayout.Label(_areaCookieTrianglePickCount + "/3", GUILayout.Width(28f));
                }
                if (shapeProperty != null && !shapeProperty.hasMultipleDifferentValues && shapeProperty.intValue == AreaCookieCustomTriangleShape)
                    GUILayout.Label("Custom", GUILayout.Width(54f));
            }
        }

        // Draws the assigned guide image, cookie image, or a blank 1920x1080 canvas, then applies drag or point-click selections to AreaCookieCrop.
        private void DrawAreaCookieCropPreview(SerializedProperty cropProperty, SerializedProperty shapeProperty, SerializedProperty rotationProperty, SerializedProperty triangleAProperty, SerializedProperty triangleBProperty, SerializedProperty triangleCProperty, UnityEngine.Object previewSource, UnityEngine.Object cookieSource) {
            float previewAspect = GetAreaCookiePreviewAspect(previewSource, cookieSource);
            float previewHeight = Mathf.Clamp((EditorGUIUtility.currentViewWidth - 40f) / previewAspect, AreaCookiePreviewMinHeight, AreaCookiePreviewMaxHeight);
            Rect previewRect = EditorGUI.IndentedRect(EditorGUILayout.GetControlRect(false, previewHeight));
            Rect canvasRect = FitRectToAspect(previewRect, previewAspect);
            Rect imageRect = GetAreaCookiePreviewImageRect(canvasRect);
            bool navigationHandled = HandleAreaCookiePreviewNavigation(canvasRect);
            if (navigationHandled) imageRect = GetAreaCookiePreviewImageRect(canvasRect);
            if (!navigationHandled) HandleAreaCookieCropPreviewInput(canvasRect, imageRect, cropProperty, shapeProperty, rotationProperty, triangleAProperty, triangleBProperty, triangleCProperty);

            if (Event.current.type != EventType.Repaint) return;
            EditorGUI.DrawRect(previewRect, _areaCookiePreviewBackgroundColor);
            GUI.BeginClip(canvasRect);
            Rect localImageRect = new Rect(imageRect.x - canvasRect.x, imageRect.y - canvasRect.y, imageRect.width, imageRect.height);
            Texture previewTexture = GetAreaCookiePreviewTexture(previewSource, cookieSource);
            if (previewTexture != null) EditorGUI.DrawPreviewTexture(localImageRect, previewTexture, null, ScaleMode.StretchToFill);
            else EditorGUI.DrawRect(localImageRect, Color.black);

            Rect cropRect = CropToPreviewRect(localImageRect, GetSafeAreaCookieCrop(cropProperty.vector4Value));
            int shape = shapeProperty != null ? Mathf.Clamp(shapeProperty.intValue, 0, 4) : 0;
            if (shapeProperty != null && shapeProperty.intValue == AreaCookieCustomTriangleShape) shape = AreaCookieCustomTriangleShape;
            float rotation = rotationProperty != null ? GetSafeAreaCookieCropRotation(rotationProperty.floatValue) : 0f;
            DrawAreaCookieCropShapeOverlay(cropRect, shape, rotation, GetVectorPropertyXY(triangleAProperty, GetDefaultAreaCookieTriangleA()), GetVectorPropertyXY(triangleBProperty, GetDefaultAreaCookieTriangleB()), GetVectorPropertyXY(triangleCProperty, GetDefaultAreaCookieTriangleC()));
            if (_isPickingAreaCookieTriangle) DrawAreaCookieTrianglePickOverlay(new Rect(0f, 0f, canvasRect.width, canvasRect.height), localImageRect);
            GUI.EndClip();
            DrawRectOutline(canvasRect, _areaCookiePreviewBorderColor, 1f);
        }

        private bool HandleAreaCookiePreviewNavigation(Rect canvasRect) {
            int controlID = GUIUtility.GetControlID(FocusType.Passive, canvasRect);
            Event currentEvent = Event.current;
            EventType eventType = currentEvent.GetTypeForControl(controlID);

            if (eventType == EventType.ScrollWheel && canvasRect.Contains(currentEvent.mousePosition)) {
                Rect oldImageRect = GetAreaCookiePreviewImageRect(canvasRect);
                Vector2 cursorUv = PreviewPointToAreaCookieUv(currentEvent.mousePosition, oldImageRect);
                float zoomFactor = Mathf.Pow(1.15f, -currentEvent.delta.y);
                float nextZoom = Mathf.Clamp(_areaCookiePreviewZoom * zoomFactor, 1f, AreaCookiePreviewMaxZoom);
                if (!Mathf.Approximately(nextZoom, _areaCookiePreviewZoom)) {
                    _areaCookiePreviewZoom = nextZoom;
                    float imageWidth = canvasRect.width * _areaCookiePreviewZoom;
                    float imageHeight = canvasRect.height * _areaCookiePreviewZoom;
                    _areaCookiePreviewCenter.x = cursorUv.x - (currentEvent.mousePosition.x - canvasRect.center.x) / Mathf.Max(imageWidth, 0.0001f);
                    _areaCookiePreviewCenter.y = cursorUv.y + (currentEvent.mousePosition.y - canvasRect.center.y) / Mathf.Max(imageHeight, 0.0001f);
                    ClampAreaCookiePreviewCenter();
                }
                currentEvent.Use();
                Repaint();
                return true;
            }

            if (eventType == EventType.MouseDown && canvasRect.Contains(currentEvent.mousePosition) && (currentEvent.button == 2 || currentEvent.button == 0 && currentEvent.alt)) {
                GUIUtility.hotControl = controlID;
                _isPanningAreaCookiePreview = true;
                _areaCookiePreviewPanPosition = currentEvent.mousePosition;
                _isDraggingAreaCookieCrop = false;
                currentEvent.Use();
                return true;
            }

            if (eventType == EventType.MouseDrag && GUIUtility.hotControl == controlID && _isPanningAreaCookiePreview) {
                Vector2 delta = currentEvent.mousePosition - _areaCookiePreviewPanPosition;
                Rect imageRect = GetAreaCookiePreviewImageRect(canvasRect);
                _areaCookiePreviewCenter.x -= delta.x / Mathf.Max(imageRect.width, 0.0001f);
                _areaCookiePreviewCenter.y += delta.y / Mathf.Max(imageRect.height, 0.0001f);
                _areaCookiePreviewPanPosition = currentEvent.mousePosition;
                ClampAreaCookiePreviewCenter();
                currentEvent.Use();
                Repaint();
                return true;
            }

            if (eventType == EventType.MouseUp && GUIUtility.hotControl == controlID && _isPanningAreaCookiePreview) {
                _isPanningAreaCookiePreview = false;
                GUIUtility.hotControl = 0;
                currentEvent.Use();
                return true;
            }

            return false;
        }

        private Rect GetAreaCookiePreviewImageRect(Rect canvasRect) {
            ClampAreaCookiePreviewCenter();
            float width = canvasRect.width * _areaCookiePreviewZoom;
            float height = canvasRect.height * _areaCookiePreviewZoom;
            return new Rect(
                canvasRect.center.x - _areaCookiePreviewCenter.x * width,
                canvasRect.center.y - (1f - _areaCookiePreviewCenter.y) * height,
                width,
                height
            );
        }

        private void ClampAreaCookiePreviewCenter() {
            _areaCookiePreviewZoom = Mathf.Clamp(_areaCookiePreviewZoom, 1f, AreaCookiePreviewMaxZoom);
            float edge = 0.5f / _areaCookiePreviewZoom;
            _areaCookiePreviewCenter.x = Mathf.Clamp(_areaCookiePreviewCenter.x, edge, 1f - edge);
            _areaCookiePreviewCenter.y = Mathf.Clamp(_areaCookiePreviewCenter.y, edge, 1f - edge);
        }

        private void ResetAreaCookiePreviewView() {
            _areaCookiePreviewZoom = 1f;
            _areaCookiePreviewCenter = new Vector2(0.5f, 0.5f);
            _isPanningAreaCookiePreview = false;
            Repaint();
        }

        // Handles click-drag crop selection or the three-click custom triangle picker.
        private void HandleAreaCookieCropPreviewInput(Rect canvasRect, Rect imageRect, SerializedProperty cropProperty, SerializedProperty shapeProperty, SerializedProperty rotationProperty, SerializedProperty triangleAProperty, SerializedProperty triangleBProperty, SerializedProperty triangleCProperty) {
            if (_isPickingAreaCookieTriangle) {
                HandleAreaCookieTrianglePickerInput(canvasRect, imageRect, cropProperty, shapeProperty, rotationProperty, triangleAProperty, triangleBProperty, triangleCProperty);
                return;
            }

            int controlID = GUIUtility.GetControlID(FocusType.Passive, canvasRect);
            Event currentEvent = Event.current;
            switch (currentEvent.GetTypeForControl(controlID)) {
                case EventType.MouseDown:
                    if (currentEvent.button != 0 || !canvasRect.Contains(currentEvent.mousePosition)) return;
                    GUIUtility.hotControl = controlID;
                    _isDraggingAreaCookieCrop = true;
                    _areaCookieCropHasDragged = false;
                    _areaCookieCropDragStart = ClampPointToRect(currentEvent.mousePosition, canvasRect);
                    currentEvent.Use();
                    break;
                case EventType.MouseDrag:
                    if (GUIUtility.hotControl != controlID || !_isDraggingAreaCookieCrop) return;
                    _areaCookieCropHasDragged = true;
                    SetAreaCookieCropFromPreviewDrag(canvasRect, imageRect, cropProperty, currentEvent);
                    currentEvent.Use();
                    break;
                case EventType.MouseUp:
                    if (GUIUtility.hotControl != controlID || !_isDraggingAreaCookieCrop) return;
                    if (_areaCookieCropHasDragged) SetAreaCookieCropFromPreviewDrag(canvasRect, imageRect, cropProperty, currentEvent);
                    _isDraggingAreaCookieCrop = false;
                    _areaCookieCropHasDragged = false;
                    GUIUtility.hotControl = 0;
                    currentEvent.Use();
                    break;
            }
        }

        // Collects three preview clicks and converts them into a custom crop-local triangle.
        private void HandleAreaCookieTrianglePickerInput(Rect canvasRect, Rect imageRect, SerializedProperty cropProperty, SerializedProperty shapeProperty, SerializedProperty rotationProperty, SerializedProperty triangleAProperty, SerializedProperty triangleBProperty, SerializedProperty triangleCProperty) {
            int controlID = GUIUtility.GetControlID(FocusType.Passive, canvasRect);
            Event currentEvent = Event.current;
            switch (currentEvent.GetTypeForControl(controlID)) {
                case EventType.MouseDown:
                    if (!canvasRect.Contains(currentEvent.mousePosition)) return;
                    if (currentEvent.button == 1) {
                        CancelAreaCookieTrianglePick();
                        currentEvent.Use();
                        return;
                    }
                    if (currentEvent.button != 0) return;
                    GUIUtility.hotControl = controlID;
                    _areaCookieTrianglePickPoints[Mathf.Clamp(_areaCookieTrianglePickCount, 0, 2)] = PreviewPointToAreaCookieUv(currentEvent.mousePosition, imageRect);
                    _areaCookieTrianglePickCount++;
                    if (_areaCookieTrianglePickCount >= 3) ApplyAreaCookieTrianglePick(imageRect, cropProperty, shapeProperty, rotationProperty, triangleAProperty, triangleBProperty, triangleCProperty);
                    GUI.changed = true;
                    currentEvent.Use();
                    Repaint();
                    break;
                case EventType.MouseUp:
                    if (GUIUtility.hotControl != controlID) return;
                    GUIUtility.hotControl = 0;
                    currentEvent.Use();
                    break;
                case EventType.KeyDown:
                    if (currentEvent.keyCode != KeyCode.Escape) return;
                    CancelAreaCookieTrianglePick();
                    currentEvent.Use();
                    break;
                case EventType.MouseMove:
                    if (canvasRect.Contains(currentEvent.mousePosition)) Repaint();
                    break;
            }
        }

        // Applies the collected absolute preview points as a crop rectangle plus crop-local triangle points.
        private void ApplyAreaCookieTrianglePick(Rect imageRect, SerializedProperty cropProperty, SerializedProperty shapeProperty, SerializedProperty rotationProperty, SerializedProperty triangleAProperty, SerializedProperty triangleBProperty, SerializedProperty triangleCProperty) {
            if (cropProperty == null || shapeProperty == null || triangleAProperty == null || triangleBProperty == null || triangleCProperty == null) {
                CancelAreaCookieTrianglePick();
                return;
            }

            Vector2 a = _areaCookieTrianglePickPoints[0];
            Vector2 b = _areaCookieTrianglePickPoints[1];
            Vector2 c = _areaCookieTrianglePickPoints[2];
            float left = Mathf.Min(a.x, Mathf.Min(b.x, c.x));
            float right = Mathf.Max(a.x, Mathf.Max(b.x, c.x));
            float bottom = Mathf.Min(a.y, Mathf.Min(b.y, c.y));
            float top = Mathf.Max(a.y, Mathf.Max(b.y, c.y));
            ExpandAreaCookieTriangleBounds(ref left, ref right, Mathf.Max(AreaCookieCropMinSize, AreaCookieCropMinPreviewPixels / Mathf.Max(imageRect.width, 1f)));
            ExpandAreaCookieTriangleBounds(ref bottom, ref top, Mathf.Max(AreaCookieCropMinSize, AreaCookieCropMinPreviewPixels / Mathf.Max(imageRect.height, 1f)));

            Vector4 crop = GetSafeAreaCookieCrop(new Vector4(left, bottom, right - left, top - bottom));
            cropProperty.vector4Value = crop;
            shapeProperty.intValue = AreaCookieCustomTriangleShape;
            if (rotationProperty != null) rotationProperty.floatValue = 0f;
            triangleAProperty.vector4Value = AreaCookieUvToCropLocalPoint(a, crop);
            triangleBProperty.vector4Value = AreaCookieUvToCropLocalPoint(b, crop);
            triangleCProperty.vector4Value = AreaCookieUvToCropLocalPoint(c, crop);
            CancelAreaCookieTrianglePick();
        }

        // Keeps a clicked triangle crop from becoming too small to edit or bake.
        private void ExpandAreaCookieTriangleBounds(ref float min, ref float max, float minSize) {
            min = Mathf.Clamp01(min);
            max = Mathf.Clamp01(max);
            if (max - min >= minSize) return;
            float size = Mathf.Min(minSize, 1f);
            float center = (min + max) * 0.5f;
            min = Mathf.Clamp(center - size * 0.5f, 0f, 1f - size);
            max = min + size;
        }

        // Stops the point picker without changing the current crop.
        private void CancelAreaCookieTrianglePick() {
            _isPickingAreaCookieTriangle = false;
            _areaCookieTrianglePickCount = 0;
            _isDraggingAreaCookieCrop = false;
            _areaCookieCropHasDragged = false;
            GUIUtility.hotControl = 0;
            Repaint();
        }

        // Converts a preview drag rectangle into normalized lower-left crop coordinates.
        private void SetAreaCookieCropFromPreviewDrag(Rect canvasRect, Rect imageRect, SerializedProperty cropProperty, Event currentEvent) {
            Vector2 end = ClampPointToRect(currentEvent.mousePosition, canvasRect);
            if (currentEvent.shift) end = ClampPointToRect(GetSquareDragEnd(_areaCookieCropDragStart, end), canvasRect);

            Vector2 startUv = PreviewPointToAreaCookieUv(_areaCookieCropDragStart, imageRect);
            Vector2 endUv = PreviewPointToAreaCookieUv(end, imageRect);
            float left = Mathf.Min(startUv.x, endUv.x);
            float right = Mathf.Max(startUv.x, endUv.x);
            float bottom = Mathf.Min(startUv.y, endUv.y);
            float top = Mathf.Max(startUv.y, endUv.y);
            float minWidth = AreaCookieCropMinPreviewPixels / Mathf.Max(imageRect.width, 1f);
            float minHeight = AreaCookieCropMinPreviewPixels / Mathf.Max(imageRect.height, 1f);
            ExpandAreaCookieTriangleBounds(ref left, ref right, Mathf.Max(AreaCookieCropMinSize, minWidth));
            ExpandAreaCookieTriangleBounds(ref bottom, ref top, Mathf.Max(AreaCookieCropMinSize, minHeight));

            Vector4 crop = new Vector4(left, bottom, right - left, top - bottom);
            cropProperty.vector4Value = GetSafeAreaCookieCrop(crop);
            GUI.changed = true;
        }

        // Converts a preview-space point to normalized image UV with a lower-left origin.
        private Vector2 PreviewPointToAreaCookieUv(Vector2 point, Rect canvasRect) {
            Vector2 clamped = ClampPointToRect(point, canvasRect);
            return new Vector2(
                Mathf.Clamp01((clamped.x - canvasRect.x) / Mathf.Max(canvasRect.width, 0.0001f)),
                Mathf.Clamp01((canvasRect.yMax - clamped.y) / Mathf.Max(canvasRect.height, 0.0001f))
            );
        }

        // Converts normalized image UV with a lower-left origin to preview-space coordinates.
        private Vector2 AreaCookieUvToPreviewPoint(Vector2 uv, Rect canvasRect) {
            return new Vector2(
                canvasRect.x + Mathf.Clamp01(uv.x) * canvasRect.width,
                canvasRect.yMax - Mathf.Clamp01(uv.y) * canvasRect.height
            );
        }

        // Converts an absolute image UV to the saved crop-local triangle point format.
        private Vector4 AreaCookieUvToCropLocalPoint(Vector2 uv, Vector4 crop) {
            float x = (Mathf.Clamp01(uv.x) - crop.x) / Mathf.Max(crop.z, AreaCookieCropMinSize);
            float y = (Mathf.Clamp01(uv.y) - crop.y) / Mathf.Max(crop.w, AreaCookieCropMinSize);
            return GetSafeAreaCookieCropTrianglePoint(new Vector4(x, y, 0f, 0f));
        }

        // Returns the drag end point adjusted to a screen-square box around the drag start.
        private Vector2 GetSquareDragEnd(Vector2 start, Vector2 end) {
            Vector2 delta = end - start;
            float side = Mathf.Min(Mathf.Abs(delta.x), Mathf.Abs(delta.y));
            if (side <= 0f) side = Mathf.Max(Mathf.Abs(delta.x), Mathf.Abs(delta.y));
            float xSign = delta.x < 0f ? -1f : 1f;
            float ySign = delta.y < 0f ? -1f : 1f;
            return new Vector2(start.x + xSign * side, start.y + ySign * side);
        }

        // Fits a source aspect inside an available preview rectangle.
        private Rect FitRectToAspect(Rect rect, float aspect) {
            float width = rect.width;
            float height = width / aspect;
            if (height > rect.height) {
                height = rect.height;
                width = height * aspect;
            }
            return new Rect(rect.x + (rect.width - width) * 0.5f, rect.y + (rect.height - height) * 0.5f, width, height);
        }

        // Converts a normalized lower-left crop rectangle to preview-space coordinates.
        private Rect CropToPreviewRect(Rect canvasRect, Vector4 crop) {
            return new Rect(
                canvasRect.x + crop.x * canvasRect.width,
                canvasRect.y + (1f - crop.y - crop.w) * canvasRect.height,
                crop.z * canvasRect.width,
                crop.w * canvasRect.height
            );
        }

        // Uses the assigned guide/cookie texture aspect when possible, otherwise falls back to a blank 1920x1080 canvas.
        private float GetAreaCookiePreviewAspect(UnityEngine.Object previewSource, UnityEngine.Object cookieSource) {
            Texture previewTexture = GetAreaCookiePreviewTexture(previewSource, cookieSource);
            if (previewTexture == null || previewTexture.width <= 0 || previewTexture.height <= 0) return AreaCookiePreviewAspect;
            return (float)previewTexture.width / previewTexture.height;
        }

        // Returns the texture to display for visual crop picking.
        private Texture GetAreaCookiePreviewTexture(UnityEngine.Object previewSource, UnityEngine.Object cookieSource) {
            if (previewSource is Texture previewTexture) return previewTexture;
            if (cookieSource is Texture texture) return texture;
            if (cookieSource is Material material) return material.mainTexture;
            return null;
        }

        // Clamps a crop rectangle to a valid normalized subregion.
        private Vector4 GetSafeAreaCookieCrop(Vector4 crop) {
            float width = Mathf.Clamp(Mathf.Abs(crop.z), AreaCookieCropMinSize, 1f);
            float height = Mathf.Clamp(Mathf.Abs(crop.w), AreaCookieCropMinSize, 1f);
            float offsetX = Mathf.Clamp(crop.x, 0f, 1f - width);
            float offsetY = Mathf.Clamp(crop.y, 0f, 1f - height);
            return new Vector4(offsetX, offsetY, width, height);
        }

        // Clamps a custom triangle point to normalized crop-local coordinates.
        private Vector4 GetSafeAreaCookieCropTrianglePoint(Vector4 point) {
            return new Vector4(Mathf.Clamp01(point.x), Mathf.Clamp01(point.y), 0f, 0f);
        }

        private Vector4 GetDefaultAreaCookieTriangleA() {
            return new Vector4(0f, 0f, 0f, 0f);
        }

        private Vector4 GetDefaultAreaCookieTriangleB() {
            return new Vector4(1f, 0f, 0f, 0f);
        }

        private Vector4 GetDefaultAreaCookieTriangleC() {
            return new Vector4(0f, 1f, 0f, 0f);
        }

        // Reads a Vector4 serialized point safely for preview drawing.
        private Vector4 GetVectorPropertyXY(SerializedProperty property, Vector4 fallback) {
            return property != null && !property.hasMultipleDifferentValues ? GetSafeAreaCookieCropTrianglePoint(property.vector4Value) : fallback;
        }

        // Keeps rotations bounded for serialized data and preview math.
        private float GetSafeAreaCookieCropRotation(float rotation) {
            if (rotation != rotation) return 0f;
            float safeRotation = Mathf.Clamp(rotation, -360f, 360f);
            if (safeRotation <= -180f) safeRotation += 360f;
            else if (safeRotation > 180f) safeRotation -= 360f;
            return safeRotation;
        }

        // Clamps a point to a preview rectangle.
        private Vector2 ClampPointToRect(Vector2 point, Rect rect) {
            return new Vector2(Mathf.Clamp(point.x, rect.xMin, rect.xMax), Mathf.Clamp(point.y, rect.yMin, rect.yMax));
        }

        // Draws the in-progress three-click triangle points over the crop preview.
        private void DrawAreaCookieTrianglePickOverlay(Rect canvasRect, Rect imageRect) {
            if (_areaCookieTrianglePickCount <= 0) return;
            Handles.BeginGUI();
            Handles.color = _areaCookieCropBorderColor;
            Vector3[] points = new Vector3[_areaCookieTrianglePickCount];
            for (int i = 0; i < _areaCookieTrianglePickCount; i++) {
                Vector2 previewPoint = AreaCookieUvToPreviewPoint(_areaCookieTrianglePickPoints[i], imageRect);
                points[i] = new Vector3(previewPoint.x, previewPoint.y, 0f);
                Handles.DrawSolidDisc(points[i], Vector3.forward, AreaCookieTrianglePointRadius);
            }
            if (_areaCookieTrianglePickCount > 1) Handles.DrawAAPolyLine(2f, points);
            if (_areaCookieTrianglePickCount == 2 && canvasRect.Contains(Event.current.mousePosition)) {
                Vector2 hoverPoint = ClampPointToRect(Event.current.mousePosition, canvasRect);
                Handles.DrawAAPolyLine(1f, points[1], new Vector3(hoverPoint.x, hoverPoint.y, 0f));
            }
            Handles.EndGUI();
        }

        // Draws either a rectangle overlay or the selected triangular crop mask with rotation applied.
        private void DrawAreaCookieCropShapeOverlay(Rect cropRect, int shape, float rotation, Vector4 triangleA, Vector4 triangleB, Vector4 triangleC) {
            Vector3[] points = GetAreaCookieShapeOverlayPoints(cropRect, shape, rotation, triangleA, triangleB, triangleC);
            if (points.Length < 3) return;
            if (shape > 0 || !Mathf.Approximately(rotation, 0f)) DrawRectOutline(cropRect, new Color(_areaCookieCropBorderColor.r, _areaCookieCropBorderColor.g, _areaCookieCropBorderColor.b, 0.35f), 1f);
            Handles.BeginGUI();
            Handles.color = _areaCookieCropFillColor;
            Handles.DrawAAConvexPolygon(points);
            Handles.color = _areaCookieCropBorderColor;
            Handles.DrawAAPolyLine(2f, CloseAreaCookiePolygon(points));
            Handles.EndGUI();
        }

        // Returns preview-space vertices matching the shader's crop shape after rotation and clipping.
        private Vector3[] GetAreaCookieShapeOverlayPoints(Rect rect, int shape, float rotation) {
            return GetAreaCookieShapeOverlayPoints(rect, shape, rotation, GetDefaultAreaCookieTriangleA(), GetDefaultAreaCookieTriangleB(), GetDefaultAreaCookieTriangleC());
        }

        // Returns preview-space vertices matching the shader's crop shape after rotation and clipping.
        private Vector3[] GetAreaCookieShapeOverlayPoints(Rect rect, int shape, float rotation, Vector4 triangleA, Vector4 triangleB, Vector4 triangleC) {
            List<Vector2> points = GetAreaCookieShapeUnitPoints(shape, triangleA, triangleB, triangleC);
            float aspect = rect.height > 0f ? rect.width / rect.height : 1f;
            for (int i = 0; i < points.Count; i++) points[i] = RotateAreaCookieUnitPoint(points[i], rotation, aspect);
            points = ClipAreaCookiePolygonToUnitRect(points);
            Vector3[] previewPoints = new Vector3[points.Count];
            for (int i = 0; i < points.Count; i++) previewPoints[i] = new Vector3(rect.x + points[i].x * rect.width, rect.y + points[i].y * rect.height, 0f);
            return previewPoints;
        }

        // Returns unit-space vertices in preview coordinates; Y grows downward to match IMGUI.
        private List<Vector2> GetAreaCookieShapeUnitPoints(int shape) {
            return GetAreaCookieShapeUnitPoints(shape, GetDefaultAreaCookieTriangleA(), GetDefaultAreaCookieTriangleB(), GetDefaultAreaCookieTriangleC());
        }

        // Returns unit-space vertices in preview coordinates; Y grows downward to match IMGUI.
        private List<Vector2> GetAreaCookieShapeUnitPoints(int shape, Vector4 triangleA, Vector4 triangleB, Vector4 triangleC) {
            if (shape == AreaCookieCustomTriangleShape)
                return new List<Vector2> { new Vector2(triangleA.x, 1f - triangleA.y), new Vector2(triangleB.x, 1f - triangleB.y), new Vector2(triangleC.x, 1f - triangleC.y) };
            if (shape == 1) return new List<Vector2> { new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 0f) };
            if (shape == 2) return new List<Vector2> { new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) };
            if (shape == 3) return new List<Vector2> { new Vector2(0f, 1f), new Vector2(0f, 0f), new Vector2(1f, 0f) };
            if (shape == 4) return new List<Vector2> { new Vector2(1f, 1f), new Vector2(0f, 0f), new Vector2(1f, 0f) };
            return new List<Vector2> { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
        }

        // Applies the same fitted center rotation used by the cookie crop shader, expressed in preview unit coordinates.
        private Vector2 RotateAreaCookieUnitPoint(Vector2 point, float rotation, float aspect) {
            if (Mathf.Approximately(rotation, 0f)) return point;
            float radians = rotation * Mathf.Deg2Rad;
            float sin = Mathf.Sin(radians);
            float cos = Mathf.Cos(radians);
            float fitScale = GetAreaCookieRotationFitScale(sin, cos, aspect);
            Vector2 delta = (point - new Vector2(0.5f, 0.5f)) * fitScale;
            return new Vector2(0.5f + delta.x * cos - delta.y * sin, 0.5f + delta.x * sin + delta.y * cos);
        }

        // Returns the largest uniform scale that keeps a rotated crop inside its selected box.
        private float GetAreaCookieRotationFitScale(float sin, float cos, float aspect) {
            float safeAspect = Mathf.Max(Mathf.Abs(aspect), 0.0001f);
            float absSin = Mathf.Abs(sin);
            float absCos = Mathf.Abs(cos);
            float scaleX = safeAspect / Mathf.Max(absCos * safeAspect + absSin, 0.0001f);
            float scaleY = 1f / Mathf.Max(absSin * safeAspect + absCos, 0.0001f);
            return Mathf.Max(Mathf.Min(scaleX, scaleY), 0.0001f);
        }

        // Clips the overlay to guard against tiny floating-point edge cases.
        private List<Vector2> ClipAreaCookiePolygonToUnitRect(List<Vector2> points) {
            points = ClipAreaCookiePolygon(points, 0);
            points = ClipAreaCookiePolygon(points, 1);
            points = ClipAreaCookiePolygon(points, 2);
            return ClipAreaCookiePolygon(points, 3);
        }

        // Clips a convex polygon against one edge of the unit crop box.
        private List<Vector2> ClipAreaCookiePolygon(List<Vector2> points, int edge) {
            List<Vector2> output = new List<Vector2>();
            int count = points.Count;
            if (count == 0) return output;
            Vector2 previous = points[count - 1];
            bool previousInside = IsInsideAreaCookieClipEdge(previous, edge);
            for (int i = 0; i < count; i++) {
                Vector2 current = points[i];
                bool currentInside = IsInsideAreaCookieClipEdge(current, edge);
                if (currentInside) {
                    if (!previousInside) output.Add(IntersectAreaCookieClipEdge(previous, current, edge));
                    output.Add(current);
                } else if (previousInside) {
                    output.Add(IntersectAreaCookieClipEdge(previous, current, edge));
                }
                previous = current;
                previousInside = currentInside;
            }
            return output;
        }

        // Returns whether a unit point is inside the requested crop-box edge.
        private bool IsInsideAreaCookieClipEdge(Vector2 point, int edge) {
            if (edge == 0) return point.x >= 0f;
            if (edge == 1) return point.x <= 1f;
            if (edge == 2) return point.y >= 0f;
            return point.y <= 1f;
        }

        // Intersects a polygon edge with one crop-box edge.
        private Vector2 IntersectAreaCookieClipEdge(Vector2 from, Vector2 to, int edge) {
            Vector2 delta = to - from;
            float t = 0f;
            if (edge == 0) t = Mathf.Abs(delta.x) > 0.00001f ? (0f - from.x) / delta.x : 0f;
            else if (edge == 1) t = Mathf.Abs(delta.x) > 0.00001f ? (1f - from.x) / delta.x : 0f;
            else if (edge == 2) t = Mathf.Abs(delta.y) > 0.00001f ? (0f - from.y) / delta.y : 0f;
            else t = Mathf.Abs(delta.y) > 0.00001f ? (1f - from.y) / delta.y : 0f;
            return from + delta * Mathf.Clamp01(t);
        }

        // Returns a copy with the first point appended for outline drawing.
        private Vector3[] CloseAreaCookiePolygon(Vector3[] points) {
            Vector3[] closed = new Vector3[points.Length + 1];
            for (int i = 0; i < points.Length; i++) closed[i] = points[i];
            closed[points.Length] = points[0];
            return closed;
        }

        // Draws a crisp IMGUI rectangle outline.
        private void DrawRectOutline(Rect rect, Color color, float thickness) {
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, thickness), color);
            EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - thickness, rect.width, thickness), color);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, thickness, rect.height), color);
            EditorGUI.DrawRect(new Rect(rect.xMax - thickness, rect.y, thickness, rect.height), color);
        }

        // Resolves and draws a named texture-or-material serialized property.
        private void DrawTextureMaterialField(string propertyName, string acceptedTypesHint, bool isShadowSource) {
            SerializedProperty property = serializedObject.FindProperty(propertyName);
            DrawTextureMaterialField(property, GetPropertyContent(property), acceptedTypesHint, isShadowSource);
        }

        // Draws a filtered object field with mixed values, picker support and an empty-state hint.
        private void DrawTextureMaterialField(SerializedProperty property, GUIContent label, string acceptedTypesHint, bool isShadowSource) {
            Rect rect = EditorGUILayout.GetControlRect(true, EditorGUIUtility.singleLineHeight);
            EditorGUI.BeginProperty(rect, label, property);
            EditorGUI.showMixedValue = property.hasMultipleDifferentValues;
            int controlID = GUIUtility.GetControlID(FocusType.Keyboard, rect);
            Rect fieldRect = EditorGUI.PrefixLabel(rect, controlID, label);
            bool drawHint = !property.hasMultipleDifferentValues && property.objectReferenceValue == null;
            bool hideNativeEmptyText = drawHint && Event.current.type == EventType.Repaint;
            Color contentColor = GUI.contentColor;
            if (hideNativeEmptyText) GUI.contentColor = new Color(contentColor.r, contentColor.g, contentColor.b, 0f);

            ShowProjectionSourcePickerOnSelectorClick(property, fieldRect, controlID);
            EditorGUI.BeginChangeCheck();
            UnityEngine.Object value = EditorGUI.ObjectField(fieldRect, _emptyContent, property.objectReferenceValue, typeof(UnityEngine.Object), false);
            if (hideNativeEmptyText) GUI.contentColor = contentColor;
            if (EditorGUI.EndChangeCheck()) property.objectReferenceValue = IsSupportedTextureMaterialSource(value, isShadowSource) ? value : null;
            UpdateProjectionSourceFromPicker(property, controlID, isShadowSource);
            if (drawHint) DrawProjectionSourceHint(fieldRect, acceptedTypesHint);
            EditorGUI.showMixedValue = false;
            EditorGUI.EndProperty();
        }

        // Opens a filtered Unity object picker when the field's selector button is clicked.
        private void ShowProjectionSourcePickerOnSelectorClick(SerializedProperty property, Rect fieldRect, int controlID) {
            Event currentEvent = Event.current;
            if (currentEvent.type != EventType.MouseDown || currentEvent.button != 0) return;
            Rect selectorRect = fieldRect;
            selectorRect.xMin = selectorRect.xMax - ObjectSelectorButtonWidth;
            if (!selectorRect.Contains(currentEvent.mousePosition)) return;
            EditorGUIUtility.ShowObjectPicker<UnityEngine.Object>(property.objectReferenceValue, false, _projectionSourceObjectPickerFilter, controlID);
            currentEvent.Use();
        }

        // Accepts supported picker selections and rejects incompatible projection sources.
        private void UpdateProjectionSourceFromPicker(SerializedProperty property, int controlID, bool isShadowSource) {
            Event currentEvent = Event.current;
            if (currentEvent.type != EventType.ExecuteCommand) return;
            string commandName = currentEvent.commandName;
            if (commandName != "ObjectSelectorUpdated" && commandName != "ObjectSelectorClosed") return;
            if (EditorGUIUtility.GetObjectPickerControlID() != controlID) return;
            if (commandName == "ObjectSelectorUpdated") {
                UnityEngine.Object value = EditorGUIUtility.GetObjectPickerObject();
                property.objectReferenceValue = IsSupportedTextureMaterialSource(value, isShadowSource) ? value : null;
            }
            currentEvent.Use();
        }

        // Draws accepted source types inside an otherwise empty object field.
        private void DrawProjectionSourceHint(Rect fieldRect, string acceptedTypesHint) {
            if (Event.current.type != EventType.Repaint) return;
            if (_projectionSourceHintStyle == null) {
                _projectionSourceHintStyle = new GUIStyle(EditorStyles.label);
                RectOffset objectFieldPadding = EditorStyles.objectField.padding;
                _projectionSourceHintStyle.padding = new RectOffset(objectFieldPadding.left, 0, objectFieldPadding.top, objectFieldPadding.bottom);
                _projectionSourceHintStyle.alignment = EditorStyles.objectField.alignment;
                _projectionSourceHintStyle.normal.textColor = EditorStyles.objectField.normal.textColor;
                _projectionSourceHintStyle.clipping = TextClipping.Clip;
            }
            Rect hintRect = fieldRect;
            hintRect.xMax -= ObjectSelectorButtonWidth;
            GUI.Label(hintRect, acceptedTypesHint, _projectionSourceHintStyle);
        }

        // Validates a texture or material against the current projection and shadow requirements.
        private bool IsSupportedTextureMaterialSource(UnityEngine.Object value, bool isShadowSource) {
            if (value == null) return true;
            if (isShadowSource) return value is Texture2DArray || value is Cubemap || value is RenderTexture || value is Material;
            if (value is RenderTexture || value is Material) return true;
            if (!(value is Texture)) return false;
            int lightType = Mathf.Clamp(serializedObject.FindProperty("LightType").intValue, 0, 2);
            int projection = Mathf.Clamp(serializedObject.FindProperty("Projection").intValue, 0, 2);
            return lightType == 2 || projection == 1 || projection == 2 && (lightType == 0 || lightType == 1);
        }

        // Returns the owning Manager's culling cutoff or the package default.
        private static float GetBrightnessCutoff(PointLightVolumeInstance pointLightVolume) {
            return pointLightVolume.LightVolumeManager != null ? pointLightVolume.LightVolumeManager.LightsBrightnessCutoff : 0.35f;
        }

        // Draws the Scene View shape, range and optional debug bounds for one light.
        private void DrawVolumeGUI(PointLightVolumeInstance pointLightVolume, bool editAreaCorners) {

            Transform t = pointLightVolume.transform;
            Vector3 origin = t.position;
            float scale = GetLightHandleScale(t);
            float range = pointLightVolume.LightType != 2 && (pointLightVolume.Projection != 1 || pointLightVolume.FalloffLUT == null) ? pointLightVolume.LightSourceSize : pointLightVolume.Range;
            range *= scale;
            Color rangeVisibleColor = new Color(1f, 1f, 0f, 0.3f);
            Color rangeHiddenColor = new Color(1f, 1f, 0f, 0.075f);

            if (pointLightVolume.LightType == 0) { // Point Light Visualization

                // Calculating
                float bounds = 0;
                bool hasCalculatedRange = pointLightVolume.Projection != 1 || pointLightVolume.FalloffLUT == null;
                if (hasCalculatedRange) TryGetIntensityHandleRange(pointLightVolume, GetBrightnessCutoff(pointLightVolume), out bounds);

                // Drawing
                Handles.zTest = UnityEngine.Rendering.CompareFunction.LessEqual;
                Handles.color = hasCalculatedRange ? new Color(1f, 1f, 0f, 0.6f) : rangeVisibleColor;
                DrawPointLight(origin, range);
                Handles.color = rangeVisibleColor;
                if (hasCalculatedRange) DrawPointLight(origin, bounds);
                DrawShadowClipGUI(pointLightVolume, origin, t);

                Handles.zTest = UnityEngine.Rendering.CompareFunction.Greater;
                Handles.color = hasCalculatedRange ? new Color(1f, 1f, 0f, 0.15f) : rangeHiddenColor;
                DrawPointLight(origin, range);
                Handles.color = rangeHiddenColor;
                if (hasCalculatedRange) DrawPointLight(origin, bounds);
                DrawShadowClipGUI(pointLightVolume, origin, t);

            } else if (pointLightVolume.LightType == 1) { // Spot Light Visualization

                // Calculating
                Vector3 forward = t.forward;
                Vector3 right = t.right;
                Vector3 up = t.up;
                float halfAngleRad = Mathf.Clamp(pointLightVolume.Angle, 0.05f * Mathf.Deg2Rad, Mathf.PI);
                float bounds = 0;
                bool hasCalculatedRange = pointLightVolume.Projection != 1 || pointLightVolume.FalloffLUT == null;
                if (hasCalculatedRange) TryGetIntensityHandleRange(pointLightVolume, GetBrightnessCutoff(pointLightVolume), out bounds);

                // Drawing
                Handles.zTest = UnityEngine.Rendering.CompareFunction.LessEqual;
                Handles.color = hasCalculatedRange ? new Color(1f, 1f, 0f, 0.6f) : rangeVisibleColor;
                DrawSpotLight(origin, forward, halfAngleRad, range, right, up);

                Handles.color = rangeVisibleColor;
                if (hasCalculatedRange) DrawSpotLight(origin, forward, halfAngleRad, bounds, right, up);
                DrawShadowClipGUI(pointLightVolume, origin, t);

                Handles.zTest = UnityEngine.Rendering.CompareFunction.Greater;
                Handles.color = hasCalculatedRange ? new Color(1f, 1f, 0f, 0.15f) : rangeHiddenColor;
                DrawSpotLight(origin, forward, halfAngleRad, range, right, up);

                Handles.color = rangeHiddenColor;
                if (hasCalculatedRange) DrawSpotLight(origin, forward, halfAngleRad, bounds, right, up);
                DrawShadowClipGUI(pointLightVolume, origin, t);

            } else { // Area light

                float x = Mathf.Max(Mathf.Abs(pointLightVolume.transform.lossyScale.x), 0.001f);
                float y = Mathf.Max(Mathf.Abs(pointLightVolume.transform.lossyScale.y), 0.001f);
                int shape = Mathf.Clamp(pointLightVolume.AreaLightShape, 0, AreaLightEquilateralShape);
                bool useCustomShape = pointLightVolume.AreaLightUseCustomShape;
                TryGetIntensityHandleRange(pointLightVolume, GetBrightnessCutoff(pointLightVolume), out float areaRange);

                Handles.zTest = UnityEngine.Rendering.CompareFunction.LessEqual;
                Handles.color = new Color(1f, 1f, 0f, 0.6f);
                DrawAreaLight(origin, t.rotation, x, y, shape, useCustomShape, pointLightVolume.AreaLightShapeTriangleA, pointLightVolume.AreaLightShapeTriangleB, pointLightVolume.AreaLightShapeTriangleC);

                Handles.color = rangeVisibleColor;
                DrawAreaLightDebug(origin, t.rotation, areaRange);
                DrawShadowClipGUI(pointLightVolume, origin, t);

                Handles.zTest = UnityEngine.Rendering.CompareFunction.Greater;
                Handles.color = new Color(1f, 1f, 0f, 0.15f);
                DrawAreaLight(origin, t.rotation, x, y, shape, useCustomShape, pointLightVolume.AreaLightShapeTriangleA, pointLightVolume.AreaLightShapeTriangleB, pointLightVolume.AreaLightShapeTriangleC);

                Handles.color = rangeHiddenColor;
                DrawAreaLightDebug(origin, t.rotation, areaRange);
                DrawShadowClipGUI(pointLightVolume, origin, t);

                if (editAreaCorners && useCustomShape) DrawAreaLightCornerHandles(pointLightVolume);

            }

        }

        // Draws each inspected light once per Scene View event. UdonSharp repeats OnSceneGUI for every target without advancing the nested Editor's target.
        private void DrawSceneGUI(SceneView sceneView) {
            if (sceneView == null || !sceneView.drawGizmos || _sceneTargets == null) return;
            HandleLightEditModeState();
            bool repaint = Event.current.type == EventType.Repaint;
            if (!repaint && !_isLightEditMode && !_isEditingAreaLightCorners) return;
            if (GizmoUtility.TryGetGizmoInfo(typeof(PointLightVolumeInstance), out GizmoInfo gizmoInfo) && gizmoInfo.hasGizmo && !gizmoInfo.gizmoEnabled) return;

            Color previousColor = Handles.color;
            Matrix4x4 previousMatrix = Handles.matrix;
            var previousZTest = Handles.zTest;
            try {
                Handles.matrix = Matrix4x4.identity;
                GameObject activeObject = Selection.activeGameObject;
                var stage = UnityEditor.SceneManagement.StageUtility.GetCurrentStageHandle();
                for (int i = 0; i < _sceneTargets.Length; i++) {
                    PointLightVolumeInstance volume = _sceneTargets[i] as PointLightVolumeInstance;
                    if (volume == null || !stage.Contains(volume.gameObject) || SceneVisibilityManager.instance.IsHidden(volume.gameObject)) continue;
                    bool editAreaCorners = _isEditingAreaLightCorners && volume == PointLightVolume;
                    if (repaint || editAreaCorners) DrawVolumeGUI(volume, editAreaCorners);
                    if (_isLightEditMode && activeObject == volume.gameObject) DrawLightEditHandles(volume);
                }
            } finally {
                Handles.color = previousColor;
                Handles.matrix = previousMatrix;
                Handles.zTest = previousZTest;
            }
        }

        // Draws a spotlight visualization using precalculated values
        private void DrawSpotLight(Vector3 origin, Vector3 forward, float halfAngleRad, float range, Vector3 right, Vector3 up) {

            float centerOffset = range * Mathf.Cos(halfAngleRad);
            Vector3 diskCenter = origin + forward * centerOffset;
            float radius = Mathf.Abs(range) * Mathf.Sin(halfAngleRad);
            float angleDeg = Mathf.Rad2Deg * halfAngleRad;

            Handles.DrawWireDisc(diskCenter, forward, radius);

            DrawSpotLightEdge(origin, diskCenter, right, forward, angleDeg, range, radius);
            DrawSpotLightEdge(origin, diskCenter, -right, forward, angleDeg, range, radius);
            DrawSpotLightEdge(origin, diskCenter, up, forward, angleDeg, range, radius);
            DrawSpotLightEdge(origin, diskCenter, -up, forward, angleDeg, range, radius);
        }

        // Draws one cone edge and its spherical range arc without a temporary direction array.
        private static void DrawSpotLightEdge(Vector3 origin, Vector3 diskCenter, Vector3 direction, Vector3 forward, float angle, float range, float radius) {
            Handles.DrawLine(origin, diskCenter + direction * radius);
            Handles.DrawWireArc(origin, direction, forward, angle, range);
        }

        // Draws a pointlight visualization
        private void DrawPointLight(Vector3 center, float radius) {
            Handles.DrawWireArc(center, Vector3.right, Vector3.up, 360, radius);
            Handles.DrawWireArc(center, Vector3.up, Vector3.forward, 360, radius);
            Handles.DrawWireArc(center, Vector3.forward, Vector3.right, 360, radius);
        }

        // Draws the actual perspective-camera near and far planes used by shadow baking.
        private void DrawShadowClipGUI(PointLightVolumeInstance pointLightVolume, Vector3 origin, Transform transform) {
            if (!pointLightVolume.Shadows || !pointLightVolume.DebugClipPlanes) return;

            Handles.color = Handles.zTest == UnityEngine.Rendering.CompareFunction.LessEqual ? _shadowClipVisibleColor : _shadowClipHiddenColor;
            float nearClip = pointLightVolume.GetShadowNearClip();
            float farClip = pointLightVolume.GetShadowFarClip();
            if (pointLightVolume.ShouldBakeCubemapShadows()) {
                DrawCubemapShadowClip(origin, transform.rotation, nearClip, farClip);
                return;
            }

            float halfAngleRad = Mathf.Clamp(pointLightVolume.Angle, 0.05f * Mathf.Deg2Rad, 89.95f * Mathf.Deg2Rad);
            DrawPerspectiveShadowClip(origin, transform.rotation, halfAngleRad, nearClip, farClip);
        }

        // Draws all six 90-degree cubemap camera frusta as their shared inner and outer cubes.
        private void DrawCubemapShadowClip(Vector3 origin, Quaternion rotation, float nearClip, float farClip) {
            Matrix4x4 previousMatrix = Handles.matrix;
            Handles.matrix = Matrix4x4.TRS(origin, rotation, Vector3.one);

            Handles.DrawWireCube(Vector3.zero, Vector3.one * (nearClip * 2f));
            Handles.DrawWireCube(Vector3.zero, Vector3.one * (farClip * 2f));
            DrawShadowClipLine(new Vector3(-nearClip, -nearClip, -nearClip), new Vector3(-farClip, -farClip, -farClip));
            DrawShadowClipLine(new Vector3(-nearClip, -nearClip, nearClip), new Vector3(-farClip, -farClip, farClip));
            DrawShadowClipLine(new Vector3(-nearClip, nearClip, -nearClip), new Vector3(-farClip, farClip, -farClip));
            DrawShadowClipLine(new Vector3(-nearClip, nearClip, nearClip), new Vector3(-farClip, farClip, farClip));
            DrawShadowClipLine(new Vector3(nearClip, -nearClip, -nearClip), new Vector3(farClip, -farClip, -farClip));
            DrawShadowClipLine(new Vector3(nearClip, -nearClip, nearClip), new Vector3(farClip, -farClip, farClip));
            DrawShadowClipLine(new Vector3(nearClip, nearClip, -nearClip), new Vector3(farClip, farClip, -farClip));
            DrawShadowClipLine(new Vector3(nearClip, nearClip, nearClip), new Vector3(farClip, farClip, farClip));

            Handles.matrix = previousMatrix;
        }

        // Draws the square frustum of the single shadow camera used by a Spot Light.
        private void DrawPerspectiveShadowClip(Vector3 origin, Quaternion rotation, float halfAngleRad, float nearClip, float farClip) {
            float tanHalfAngle = Mathf.Tan(halfAngleRad);
            float nearHalfExtent = nearClip * tanHalfAngle;
            float farHalfExtent = farClip * tanHalfAngle;
            Matrix4x4 previousMatrix = Handles.matrix;
            Handles.matrix = Matrix4x4.TRS(origin, rotation, Vector3.one);

            DrawShadowClipPlane(nearClip, nearHalfExtent);
            DrawShadowClipPlane(farClip, farHalfExtent);
            DrawShadowClipLine(new Vector3(-nearHalfExtent, -nearHalfExtent, nearClip), new Vector3(-farHalfExtent, -farHalfExtent, farClip));
            DrawShadowClipLine(new Vector3(-nearHalfExtent, nearHalfExtent, nearClip), new Vector3(-farHalfExtent, farHalfExtent, farClip));
            DrawShadowClipLine(new Vector3(nearHalfExtent, -nearHalfExtent, nearClip), new Vector3(farHalfExtent, -farHalfExtent, farClip));
            DrawShadowClipLine(new Vector3(nearHalfExtent, nearHalfExtent, nearClip), new Vector3(farHalfExtent, farHalfExtent, farClip));

            Handles.matrix = previousMatrix;
        }

        // Draws one square clip plane in shadow-camera local space.
        private void DrawShadowClipPlane(float distance, float halfExtent) {
            Vector3 bottomLeft = new Vector3(-halfExtent, -halfExtent, distance);
            Vector3 topLeft = new Vector3(-halfExtent, halfExtent, distance);
            Vector3 topRight = new Vector3(halfExtent, halfExtent, distance);
            Vector3 bottomRight = new Vector3(halfExtent, -halfExtent, distance);
            DrawShadowClipLine(bottomLeft, topLeft);
            DrawShadowClipLine(topLeft, topRight);
            DrawShadowClipLine(topRight, bottomRight);
            DrawShadowClipLine(bottomRight, bottomLeft);
        }

        // Keeps shadow clip wire drawing in one place for both projection layouts.
        private void DrawShadowClipLine(Vector3 start, Vector3 end) {
            Handles.DrawLine(start, end);
        }

        // Draws an Area Light emitter shape and its forward direction.
        private void DrawAreaLight(Vector3 center, Quaternion rotation, float width, float height, int shape, bool useCustomShape, Vector4 triangleA, Vector4 triangleB, Vector4 triangleC) {
            Vector3[] corners = GetAreaLightShapeCorners(center, rotation, width, height, shape, useCustomShape, triangleA, triangleB, triangleC);
            for (int i = 0; i < corners.Length; i++) Handles.DrawLine(corners[i], corners[(i + 1) % corners.Length]);

            // Draw forward vector
            Handles.DrawLine(center, center + rotation * Vector3.forward * 0.5f);
        }

        // Returns Scene View vertices matching the Area Light emitter shape.
        private Vector3[] GetAreaLightShapeCorners(Vector3 center, Quaternion rotation, float width, float height, int shape, bool useCustomShape, Vector4 triangleA, Vector4 triangleB, Vector4 triangleC) {
            Vector3 right = rotation * Vector3.right * (width * 0.5f);
            Vector3 up = rotation * Vector3.up * (height * 0.5f);

            if (useCustomShape) {
                return new[] {
                    center + rotation * new Vector3(triangleA.x * width, triangleA.y * height, 0f),
                    center + rotation * new Vector3(triangleB.x * width, triangleB.y * height, 0f),
                    center + rotation * new Vector3(triangleC.x * width, triangleC.y * height, 0f)
                };
            }

            Vector3 lowerLeft = center - right - up;
            Vector3 lowerRight = center + right - up;
            Vector3 upperLeft = center - right + up;
            Vector3 upperRight = center + right + up;

            if (shape == AreaLightEquilateralShape) {
                float side = Mathf.Min(width, height * 1.1547005f);
                float triHeight = side * 0.8660254f;
                Vector3 halfRight = rotation * Vector3.right * (side * 0.5f);
                Vector3 halfUp = rotation * Vector3.up * (triHeight * 0.5f);
                return new[] { center + halfUp, center + halfRight - halfUp, center - halfRight - halfUp };
            }
            if (shape == 1) return new[] { lowerLeft, lowerRight, upperLeft };
            if (shape == 2) return new[] { lowerLeft, lowerRight, upperRight };
            if (shape == 3) return new[] { lowerLeft, upperLeft, upperRight };
            if (shape == 4) return new[] { lowerRight, upperLeft, upperRight };
            return new[] { upperRight, upperLeft, lowerLeft, lowerRight };
        }

        private void DrawAreaLightCornerHandles(PointLightVolumeInstance pointLightVolume) {
            Transform transform = pointLightVolume.transform;
            float width = Mathf.Max(Mathf.Abs(transform.lossyScale.x), 0.001f);
            float height = Mathf.Max(Mathf.Abs(transform.lossyScale.y), 0.001f);
            Vector4[] points = { pointLightVolume.AreaLightShapeTriangleA, pointLightVolume.AreaLightShapeTriangleB, pointLightVolume.AreaLightShapeTriangleC };
            string[] labels = { "A", "B", "C" };
            Quaternion rotation = transform.rotation;
            Vector3 center = transform.position;
            Vector3 right = rotation * Vector3.right;
            Vector3 up = rotation * Vector3.up;
            Handles.zTest = UnityEngine.Rendering.CompareFunction.Always;

            for (int i = 0; i < points.Length; i++) {
                Vector3 worldPoint = center + right * (points[i].x * width) + up * (points[i].y * height);
                float handleSize = HandleUtility.GetHandleSize(worldPoint) * 0.075f;
                Handles.color = i == 0 ? new Color(1f, 0.25f, 0.2f, 1f) : i == 1 ? new Color(0.25f, 1f, 0.35f, 1f) : new Color(0.25f, 0.55f, 1f, 1f);
                EditorGUI.BeginChangeCheck();
                Vector3 movedPoint = Handles.FreeMoveHandle(worldPoint, handleSize, Vector3.zero, Handles.DotHandleCap);
                Handles.Label(worldPoint + up * handleSize * 1.4f, labels[i]);
                if (!EditorGUI.EndChangeCheck()) continue;

                Vector3 delta = movedPoint - center;
                Vector4 normalizedPoint = new Vector4(
                    Mathf.Clamp(Vector3.Dot(delta, right) / width, -0.5f, 0.5f),
                    Mathf.Clamp(Vector3.Dot(delta, up) / height, -0.5f, 0.5f),
                    0f,
                    0f
                );
                Undo.RecordObject(pointLightVolume, "Edit Area Light Triangle Corner");
                if (i == 0) pointLightVolume.AreaLightShapeTriangleA = normalizedPoint;
                else if (i == 1) pointLightVolume.AreaLightShapeTriangleB = normalizedPoint;
                else pointLightVolume.AreaLightShapeTriangleC = normalizedPoint;
                pointLightVolume.AreaLightUseCustomShape = true;
                pointLightVolume.EditorApplyAuthoringData(false, false);
                EditorUtility.SetDirty(pointLightVolume);
                serializedObject.Update();
            }
        }

        // Draws the estimated culling sphere of an Area Light.
        private void DrawAreaLightDebug(Vector3 center, Quaternion rotation, float radius) {

            // Light normal
            Vector3 up = rotation * Vector3.up;
            Vector3 right = rotation * Vector3.right;
            Vector3 forward = rotation * Vector3.forward;

            Handles.DrawWireDisc(center, forward, radius);
            Handles.DrawWireArc(center, right, up * radius, 180f, radius);
            Handles.DrawWireArc(center, up, -right * radius, 180f, radius);

        }

        // Calculates squared Area Light range from emitter dimensions and minimum solid angle.
        private static float ComputeAreaLightSquaredBoundingSphere(float width, float height, float minSolidAngle) {
            float A = width * height;
            float w2 = width * width;
            float h2 = height * height;
            float B = 0.25f * (w2 + h2);
            float t = Mathf.Tan(0.25f * minSolidAngle);
            float T = t * t;
            float TB = T * B;
            float discriminant = Mathf.Sqrt(TB * TB + 4.0f * T * A * A);
            float d2 = (discriminant - TB) * 0.125f / T;
            return d2;
        }

        // Returns emitter area relative to the bounding rectangle.
        float GetAreaLightShapeAreaScale(float width, float height, int shape, bool useCustomShape, Vector4 triangleA, Vector4 triangleB, Vector4 triangleC) {
            if (useCustomShape) {
                float twiceArea = Mathf.Abs((triangleB.x - triangleA.x) * (triangleC.y - triangleA.y) - (triangleB.y - triangleA.y) * (triangleC.x - triangleA.x));
                return Mathf.Clamp01(twiceArea * 0.5f);
            }
            if (shape == 0) return 1f;
            if (shape < AreaLightEquilateralShape) return 0.5f;
            float safeWidth = Mathf.Max(Mathf.Abs(width), 0.0001f);
            float safeHeight = Mathf.Max(Mathf.Abs(height), 0.0001f);
            float side = Mathf.Min(safeWidth, safeHeight * 1.1547005f);
            return Mathf.Clamp01(0.4330127f * side * side / (safeWidth * safeHeight));
        }

        // Calculates squared Point Light range from brightness, source size and cutoff.
        private static float ComputePointLightSquaredBoundingSphere(Color color, float intensity, float size, float cutoff) {
            float L = Mathf.Max(color.r, Mathf.Max(color.g, color.b));
            return Mathf.Max(Mathf.PI * 2 * L * Mathf.Abs(intensity) / (cutoff * cutoff) - 1, 0) * size * size;
        }

        // Keeps live debug values updating while their foldout is visible in play mode.
        public override bool RequiresConstantRepaint() {
            return _debugExpanded && EditorApplication.isPlaying;
        }

    }

}
