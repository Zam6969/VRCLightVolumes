using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace VRCLightVolumes {
    // Keeps Bakery optional without a compile-time assembly reference or global scripting define.
    // Bakery is an Asset Store integration rather than a versioned UPM dependency, so current asmdefs and legacy default assemblies are resolved at editor load.
    internal static class BakeryEditorBridge {
        private const BindingFlags StaticFields = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags InstanceMethods = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        internal enum ProbeRenderMode {
            None,
            L1,
            L2
        }

        private static readonly Type BakeryVolumeType = ResolveType("BakeryVolume", "BakeryRuntimeAssembly", "Assembly-CSharp");
        private static readonly Type BakeryLightMeshType = ResolveType("BakeryLightMesh", "BakeryRuntimeAssembly", "Assembly-CSharp");
        private static readonly Type BakerySkyLightType = ResolveType("BakerySkyLight", "BakeryRuntimeAssembly", "Assembly-CSharp");
        private static readonly Type BakeryPointLightType = ResolveType("BakeryPointLight", "BakeryRuntimeAssembly", "Assembly-CSharp");
        private static readonly Type BakeryDirectLightType = ResolveType("BakeryDirectLight", "BakeryRuntimeAssembly", "Assembly-CSharp");
        private static readonly Type BakeryGroupType = ResolveType("BakeryLightmapGroup", "BakeryRuntimeAssembly", "Assembly-CSharp");
        private static readonly Type BakeryStorageType = ResolveType("ftLightmapsStorage", "BakeryRuntimeAssembly", "Assembly-CSharp");
        private static readonly Type BakeryRendererType = ResolveType("ftRenderLightmap", "BakeryEditorAssembly", "Assembly-CSharp-Editor");
        private static readonly Type BakeryBuildGraphicsType = ResolveType("ftBuildGraphics", "BakeryEditorAssembly", "Assembly-CSharp-Editor");

        private static readonly EventInfo PreFullRenderEvent = BakeryRendererType?.GetEvent("OnPreFullRender", StaticFields);
        private static readonly EventInfo FinishedRenderEvent = BakeryRendererType?.GetEvent("OnFinishedFullRender", StaticFields);
        private static readonly EventInfo FinishedProbesEvent = BakeryRendererType?.GetEvent("OnFinishedProbes", StaticFields);
        private static readonly FieldInfo BakeInProgressField = BakeryRendererType?.GetField("bakeInProgress", StaticFields);
        private static readonly FieldInfo CompressVolumesField = BakeryRendererType?.GetField("compressVolumes", StaticFields);
        private static readonly FieldInfo RenderSettingsStorageField = BakeryRendererType?.GetField("renderSettingsStorage", InstanceFields);
        private static readonly FieldInfo ForceRebuildGeometryField = BakeryRendererType?.GetField("forceRebuildGeometry", InstanceFields);
        private static readonly FieldInfo LightProbeModeField = BakeryRendererType?.GetField("lightProbeMode", StaticFields);
        private static readonly FieldInfo HasAnyProbesField = BakeryRendererType?.GetField("hasAnyProbes", StaticFields);
        private static readonly FieldInfo ApvField = BakeryRendererType?.GetField("apv", StaticFields);
        private static readonly FieldInfo FullSectorRenderField = BakeryRendererType?.GetField("fullSectorRender", StaticFields);
        private static readonly FieldInfo CurrentSectorField = BakeryRendererType?.GetField("curSector", StaticFields);
        private static readonly FieldInfo ProbesOnlyField = BakeryRendererType?.GetField("probesOnlyL1", InstanceFields);
        private static readonly FieldInfo SectorBakesChildProbesField = CurrentSectorField?.FieldType.GetField("bakeChildLightProbeGroups", InstanceFields);
        private static readonly FieldInfo LightProbeGroupField = BakeryBuildGraphicsType?.GetField("lightProbeLMGroup", StaticFields);
        private static readonly FieldInfo VolumeGroupField = BakeryBuildGraphicsType?.GetField("volumeLMGroup", StaticFields);
        private static readonly FieldInfo ImplicitGroupsField = BakeryStorageType?.GetField("implicitGroups", InstanceFields);
        private static readonly FieldInfo GroupBitmaskField = BakeryGroupType?.GetField("bitmask", InstanceFields);
        private static readonly FieldInfo FullRotationField = BakeryVolumeType?.GetField("_rotateAroundXYZ", InstanceFields);
        private static readonly FieldInfo YRotationField = BakeryVolumeType?.GetField("rotateAroundY", InstanceFields);
        private static readonly FieldInfo BakedTexture0Field = BakeryVolumeType?.GetField("bakedTexture0", InstanceFields);
        private static readonly FieldInfo BakedTexture1Field = BakeryVolumeType?.GetField("bakedTexture1", InstanceFields);
        private static readonly FieldInfo BakedTexture2Field = BakeryVolumeType?.GetField("bakedTexture2", InstanceFields);

        // Indicates whether Bakery integration is available.
        internal static bool IsAvailable => BakeryVolumeType != null && BakeryRendererType != null;

        // Exposes Bakery's optional component type to editor UI without creating a hard assembly dependency.
        internal static Type BakeryVolumeComponentType => BakeryVolumeType;

        internal static Type BakeryLightMeshComponentType => BakeryLightMeshType;

        internal static Type[] BakeryLightComponentTypes => new[] { BakerySkyLightType, BakeryPointLightType, BakeryDirectLightType, BakeryLightMeshType };

        // Whether this Bakery install can produce a mesh-light shadow mask for the realtime field.
        internal static bool SupportsDomeShadowMask => BakeryVolumeType != null && BakeryLightMeshType != null;

        // Distinguishes a missing asset from an installed version with an incompatible core schema.
        internal static bool IsInstalled => BakeryVolumeType != null || BakeryRendererType != null;

        // Indicates whether Bakery's stored and live implicit groups can accept bitmask overrides.
        internal static bool SupportsRuntimeBitmasks => IsAvailable
            && LightProbeGroupField != null
            && VolumeGroupField != null
            && ImplicitGroupsField != null
            && GroupBitmaskField?.FieldType == typeof(int);

        // Indicates whether this Bakery version exposes the dedicated full-render lifecycle used for safe finalization.
        internal static bool SupportsFullRenderLifecycle => IsAvailable
            && PreFullRenderEvent?.EventHandlerType == typeof(EventHandler)
            && FinishedRenderEvent?.EventHandlerType == typeof(EventHandler)
            && BakeInProgressField != null;

        // Checks whether Bakery volumes support full XYZ rotation.
        internal static bool SupportsFullRotation => FullRotationField != null;

        // Checks whether Bakery volumes support Y-axis rotation.
        internal static bool SupportsYRotation => YRotationField != null;

        // Whether a Bakery bake operation is currently running.
        internal static bool IsBaking => ReadStaticBool(BakeInProgressField);

        // Whether the user canceled the last Bakery render (used by the mesh-light shadow baker).
        private static readonly FieldInfo UserCanceledField = BakeryRendererType?.GetField("userCanceled", StaticFields);
        internal static bool WasCanceled => ReadStaticBool(UserCanceledField);

        // Subscribes a callback to Bakery's full-render completion event.
        internal static void SubscribeFinished(EventHandler callback) {
            SetSubscription(FinishedRenderEvent, callback, true);
        }

        // Unsubscribes a callback from Bakery's full-render completion event.
        internal static void UnsubscribeFinished(EventHandler callback) {
            SetSubscription(FinishedRenderEvent, callback, false);
        }

        // Registers the exact lifecycle events exposed by supported Bakery releases.
        internal static void SetLifecycleCallbacks(EventHandler started, EventHandler finished, EventHandler probesFinished, bool subscribe) {
            if (SupportsFullRenderLifecycle) SetSubscription(PreFullRenderEvent, started, subscribe);
            SetSubscription(FinishedRenderEvent, finished, subscribe);
            SetSubscription(FinishedProbesEvent, probesFinished, subscribe);
        }

        // Checks whether an L1/L2 full-render completion came from the dedicated Light Probe command.
        internal static bool IsProbeOnlyRender(object renderer) {
            return IsRendererInstance(renderer) && ReadInstanceBool(renderer, ProbesOnlyField);
        }

        // Bakery reloads scene settings and their preset before export and before it creates volume textures.
        internal static bool DisableVolumeCompression(object renderer) {
            if (!IsRendererInstance(renderer) || CompressVolumesField?.FieldType != typeof(bool)
                || ForceRebuildGeometryField?.FieldType != typeof(bool)) return false;
            UnityEngine.Object storage = ReadField(RenderSettingsStorageField, renderer) as UnityEngine.Object;
            using (SerializedObject settings = storage == null ? null : new SerializedObject(storage)) {
                SerializedProperty presetProperty = settings?.FindProperty("renderSettingsAsset");
                UnityEngine.Object preset = presetProperty?.propertyType == SerializedPropertyType.ObjectReference ? presetProperty.objectReferenceValue : null;
                using (SerializedObject presetSettings = preset == null ? null : new SerializedObject(preset)) {
                    if (!ReadStaticBool(CompressVolumesField) && !HasVolumeCompression(settings) && !HasVolumeCompression(presetSettings)) return false;

                    SetField(CompressVolumesField, null, false);
                    // Compressed volumes use padded probe grids. The previous export may have different dimensions.
                    SetField(ForceRebuildGeometryField, renderer, true);
                    SetUncompressedVolumeSettings(settings);
                    SetUncompressedVolumeSettings(presetSettings);
                    return true;
                }
            }
        }

        private static bool HasVolumeCompression(SerializedObject settings) {
            SerializedProperty compression = settings?.FindProperty("renderSettingsCompressVolumes");
            return compression?.propertyType == SerializedPropertyType.Boolean && compression.boolValue;
        }

        private static void SetUncompressedVolumeSettings(SerializedObject settings) {
            if (settings == null) return;
            SetBool(settings, "renderSettingsCompressVolumes", false);
            SetBool(settings, "renderSettingsForceRebuildGeometry", true);
            if (settings.ApplyModifiedPropertiesWithoutUndo()) LVUtils.MarkDirty(settings.targetObject);
        }

        // Identifies a completed classic probe render and preserves Bakery's authoritative L1/L2 mode.
        internal static ProbeRenderMode GetCompletedProbeRenderMode(object renderer) {
            if (!IsRendererInstance(renderer) || LightProbeModeField?.FieldType.IsEnum != true || HasAnyProbesField?.FieldType != typeof(bool)) return ProbeRenderMode.None;
            bool fullSectorRender = ReadStaticBool(FullSectorRenderField);
            bool sectorIncludesProbes = !fullSectorRender;
            if (fullSectorRender) {
                object sector = ReadField(CurrentSectorField, null);
                sectorIncludesProbes = sector != null && ReadInstanceBool(sector, SectorBakesChildProbesField);
            }

            return ClassifyProbeRender(
                ReadField(LightProbeModeField, null)?.ToString(),
                !SupportedRenderingFeatures.active.overridesLightProbeSystem,
                ReadStaticBool(HasAnyProbesField),
                ReadStaticBool(ApvField),
                fullSectorRender,
                sectorIncludesProbes);
        }

        internal static ProbeRenderMode ClassifyProbeRender(string mode, bool supportsClassicProbes, bool hasAnyProbes,
            bool apv, bool fullSectorRender, bool sectorIncludesProbes) {
            if (!supportsClassicProbes || !hasAnyProbes || apv || fullSectorRender && !sectorIncludesProbes) return ProbeRenderMode.None;
            if (mode == "L1") return ProbeRenderMode.L1;
            return mode == "L2" ? ProbeRenderMode.L2 : ProbeRenderMode.None;
        }

        // Synchronizes the Bakery helper component for a light volume.
        internal static void SetupVolume(LightVolumeInstance volume, bool createIfMissing) {
            if (!IsAvailable || volume == null || volume.LightVolumeManager == null) return;

            LightVolumeManager manager = volume.LightVolumeManager;
            if (!TryFindOwnedVolume(volume, out Component bakeryVolume)) return;
            if (manager.EditorIsBakeryMode && volume.Bake && bakeryVolume == null) {
                if (!createIfMissing) return;
                GameObject helper = new GameObject($"Bakery Volume - {volume.gameObject.name}") { tag = "EditorOnly" };
                try {
                    Undo.RegisterCreatedObjectUndo(helper, "Create Bakery Volume");
                    helper.transform.SetParent(volume.transform, false);
                    bakeryVolume = helper.AddComponent(BakeryVolumeType);
                    if (bakeryVolume == null) throw new InvalidOperationException("Bakery Volume component creation returned null.");
                } catch {
                    if (helper != null) UnityEngine.Object.DestroyImmediate(helper);
                    throw;
                }
            } else if ((!manager.EditorIsBakeryMode || !volume.Bake) && bakeryVolume != null) {
                GameObject helper = bakeryVolume.gameObject;
                bool inheritedPrefabObject = PrefabUtility.IsPartOfPrefabInstance(helper) && PrefabUtility.GetCorrespondingObjectFromSource(helper) != null;
                UnityEngine.Object target = inheritedPrefabObject ? bakeryVolume : helper;
                Undo.DestroyObjectImmediate(target);
                return;
            }

            if (!manager.EditorIsBakeryMode || bakeryVolume == null) return;

            bakeryVolume.gameObject.name = $"Bakery Volume - {volume.gameObject.name}";
            bakeryVolume.gameObject.tag = "EditorOnly";
            if ((bakeryVolume.gameObject.hideFlags & HideFlags.HideInHierarchy) == 0) bakeryVolume.gameObject.hideFlags |= HideFlags.HideInHierarchy;
            if ((bakeryVolume.hideFlags & HideFlags.HideInInspector) == 0) bakeryVolume.hideFlags |= HideFlags.HideInInspector;
            if (bakeryVolume.transform.parent != volume.transform) Undo.SetTransformParent(bakeryVolume.transform, volume.transform, "Parent Bakery Volume");
            bakeryVolume.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            bakeryVolume.transform.localScale = Vector3.one;

            using (SerializedObject serialized = new SerializedObject(bakeryVolume)) {
                SetBounds(serialized, "bounds", new Bounds(LightVolumeTools.GetPosition(volume), LightVolumeTools.GetScale(volume)));
                SetBool(serialized, "enableBaking", true);
                SetBool(serialized, "denoise", manager.Denoise);
                SetBool(serialized, "adaptiveRes", false);
                SetInt(serialized, "resolutionX", volume.Resolution.x);
                SetInt(serialized, "resolutionY", volume.Resolution.y);
                SetInt(serialized, "resolutionZ", volume.Resolution.z);
                SetEnum(serialized, "encoding", 0);
                if (SupportsFullRotation) {
                    SetBool(serialized, "_rotateAroundXYZ", true);
                    SetBool(serialized, "rotateAroundY", false);
                } else if (SupportsYRotation) {
                    SetBool(serialized, "rotateAroundY", true);
                }
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            LVUtils.MarkDirty(bakeryVolume);
        }

        // Imports baked Bakery textures into a light volume when needed.
        internal static bool TryImportTextures(LightVolumeInstance volume) {
            if (!IsAvailable || volume == null || !volume.Bake || !TryFindOwnedVolume(volume, out Component bakeryVolume)) return false;
            if (bakeryVolume == null) return false;

            Texture3D texture0 = ReadTexture3D(bakeryVolume, BakedTexture0Field);
            Texture3D texture1 = ReadTexture3D(bakeryVolume, BakedTexture1Field);
            Texture3D texture2 = ReadTexture3D(bakeryVolume, BakedTexture2Field);
            if (texture0 == null || volume.Texture0 == texture0 && volume.Texture1 == texture1 && volume.Texture2 == texture2) return false;

            volume.Texture0 = texture0;
            volume.Texture1 = texture1;
            volume.Texture2 = texture2;
            LVUtils.MarkDirty(volume);
            return true;
        }

        // Reads the shadow-mask texture produced by an existing Bakery Volume.
        internal static bool TryGetVolumeShadowMask(UnityEngine.Object candidate, out Texture3D shadowMask) {
            shadowMask = null;
            if (BakeryVolumeType == null || candidate == null || !BakeryVolumeType.IsInstanceOfType(candidate)) return false;
            shadowMask = ReadTexture3D((Component)candidate, "bakedMask");
            return shadowMask != null;
        }

        // Reads the directional SH textures produced by a Bakery Volume.
        internal static bool TryGetVolumeLightingTextures(UnityEngine.Object candidate, out Texture3D texture0, out Texture3D texture1, out Texture3D texture2) {
            texture0 = null;
            texture1 = null;
            texture2 = null;
            if (BakeryVolumeType == null || candidate == null || !BakeryVolumeType.IsInstanceOfType(candidate)) return false;
            Component component = candidate as Component;
            if (component == null) return false;
            texture0 = ReadTexture3D(component, "bakedTexture0");
            texture1 = ReadTexture3D(component, "bakedTexture1");
            texture2 = ReadTexture3D(component, "bakedTexture2");
            return texture0 != null;
        }

        // Includes or excludes an optional Bakery Volume from the next bake.
        internal static void SetVolumeBakingEnabled(UnityEngine.Object candidate, bool enabled) {
            if (BakeryVolumeType == null || candidate == null || !BakeryVolumeType.IsInstanceOfType(candidate)) return;
            SerializedObject serialized = new SerializedObject(candidate);
            SetBool(serialized, "enableBaking", enabled);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            LVUtils.MarkDirty(candidate);
        }

        internal static bool TryGetVolumeBakingEnabled(UnityEngine.Object candidate, out bool enabled) {
            enabled = false;
            if (BakeryVolumeType == null || candidate == null || !BakeryVolumeType.IsInstanceOfType(candidate)) return false;
            SerializedObject serialized = new SerializedObject(candidate);
            SerializedProperty property = serialized.FindProperty("enableBaking");
            if (property == null) return false;
            enabled = property.boolValue;
            return true;
        }

        // Starts Bakery's normal full render without introducing a hard dependency on Bakery assemblies.
        internal static bool TryStartFullRender(out string error) {
            error = null;
            if (BakeryRendererType == null) {
                error = "Bakery's editor renderer is not available.";
                return false;
            }
            if (IsBaking) {
                error = "Bakery is already baking.";
                return false;
            }

            try {
                FieldInfo instanceField = BakeryRendererType.GetField("instance", StaticFields);
                object instance = instanceField?.GetValue(null);
                if (instance == null) {
                    if (!typeof(ScriptableObject).IsAssignableFrom(BakeryRendererType)) {
                        error = "This Bakery version does not expose a compatible render window.";
                        return false;
                    }
                    instance = ScriptableObject.CreateInstance(BakeryRendererType);
                    instanceField?.SetValue(null, instance);
                }

                BakeryRendererType.GetMethod("Show", InstanceMethods, null, Type.EmptyTypes, null)?.Invoke(instance, null);
                BakeryRendererType.GetMethod("SaveRenderSettings", InstanceMethods, null, Type.EmptyTypes, null)?.Invoke(instance, null);
                BakeryRendererType.GetMethod("LoadRenderSettings", InstanceMethods, null, Type.EmptyTypes, null)?.Invoke(instance, null);
                MethodInfo renderButton = BakeryRendererType.GetMethod("RenderButton", InstanceMethods, null, new[] { typeof(bool) }, null);
                if (renderButton == null) {
                    error = "This Bakery version does not expose RenderButton(bool).";
                    return false;
                }
                renderButton.Invoke(instance, new object[] { false });
                return true;
            } catch (Exception exception) {
                Exception source = exception is TargetInvocationException invocation && invocation.InnerException != null ? invocation.InnerException : exception;
                error = source.Message;
                return false;
            }
        }

        // Configures the actual mesh as the only Bakery emitter for a dedicated screen-light volume pass.
        internal static bool TrySetupDomeMeshField(Renderer screenRenderer, LightVolumeManager manager, Vector3 center, Vector3 size, Vector3Int resolution, float cutoff, out UnityEngine.Object bakeryVolume, out string error) {
            bakeryVolume = null;
            error = null;
            if (!SupportsDomeShadowMask || screenRenderer == null || manager == null) {
                error = "Assign the combined dome screen renderer and install Bakery first.";
                return false;
            }

            Component lightMesh = screenRenderer.GetComponent(BakeryLightMeshType);
            if (lightMesh == null) lightMesh = screenRenderer.gameObject.AddComponent(BakeryLightMeshType);
            if (lightMesh == null) {
                error = "Bakery Light Mesh could not be added to the temporary screen emitter.";
                return false;
            }

            SerializedObject serializedLightMesh = new SerializedObject(lightMesh);
            SetColor(serializedLightMesh, "color", Color.white);
            SetFloat(serializedLightMesh, "intensity", 1f);
            SetFloat(serializedLightMesh, "cutoff", Mathf.Max(cutoff, 0.1f));
            SetInt(serializedLightMesh, "samples", 256);
            SetInt(serializedLightMesh, "samples2", 32);
            SetBool(serializedLightMesh, "selfShadow", true);
            SetBool(serializedLightMesh, "bakeToIndirect", true);
            SetBool(serializedLightMesh, "shadowmask", false);
            SetFloat(serializedLightMesh, "indirectIntensity", 1f);
            serializedLightMesh.ApplyModifiedPropertiesWithoutUndo();
            LVUtils.MarkDirty(lightMesh);

            const string helperName = "Realtime Mesh Light - Bakery Shadow Volume";
            Transform helperTransform = manager.transform.Find(helperName);
            GameObject helper = helperTransform != null ? helperTransform.gameObject : new GameObject(helperName);
            if (helperTransform == null) helper.transform.SetParent(manager.transform, false);
            Component volume = helper.GetComponent(BakeryVolumeType);
            if (volume == null) volume = helper.AddComponent(BakeryVolumeType);
            if (volume == null) {
                error = "Bakery Volume could not be created for the mesh shadow field.";
                return false;
            }

            SerializedObject serializedVolume = new SerializedObject(volume);
            SetBounds(serializedVolume, "bounds", new Bounds(center, size));
            SetBool(serializedVolume, "enableBaking", true);
            SetBool(serializedVolume, "adaptiveRes", false);
            SetBool(serializedVolume, "denoise", true);
            SetBool(serializedVolume, "isGlobal", false);
            SetInt(serializedVolume, "resolutionX", Mathf.Max(resolution.x, 4));
            SetInt(serializedVolume, "resolutionY", Mathf.Max(resolution.y, 4));
            SetInt(serializedVolume, "resolutionZ", Mathf.Max(resolution.z, 4));
            SetEnum(serializedVolume, "encoding", 0);
            serializedVolume.ApplyModifiedPropertiesWithoutUndo();
            LVUtils.MarkDirty(volume);
            bakeryVolume = volume;
            return true;
        }

        // Finds the baked Bakery Volume that most closely covers the realtime mesh-light field.
        internal static bool TryFindClosestVolumeShadowMask(Vector3 center, Vector3 size, out UnityEngine.Object bakeryVolume, out Texture3D shadowMask) {
            bakeryVolume = null;
            shadowMask = null;
            if (BakeryVolumeType == null) return false;

            Bounds targetBounds = new Bounds(center, size);
            float targetScale = Mathf.Max(size.sqrMagnitude, 0.0001f);
            float bestScore = float.PositiveInfinity;
            UnityEngine.Object[] candidates = Resources.FindObjectsOfTypeAll(BakeryVolumeType);
            for (int i = 0; i < candidates.Length; i++) {
                Component candidate = candidates[i] as Component;
                if (candidate == null || !candidate.gameObject.scene.IsValid()) continue;
                Texture3D candidateMask = ReadTexture3D(candidate, "bakedMask");
                FieldInfo boundsField = candidate.GetType().GetField("bounds", InstanceFields);
                if (candidateMask == null || boundsField == null || !(boundsField.GetValue(candidate) is Bounds candidateBounds) || !candidateBounds.Intersects(targetBounds)) continue;

                float score = (candidateBounds.center - center).sqrMagnitude / targetScale;
                score += (candidateBounds.size - size).sqrMagnitude / targetScale;
                if (score >= bestScore) continue;
                bestScore = score;
                bakeryVolume = candidate;
                shadowMask = candidateMask;
            }
            return bakeryVolume != null && shadowMask != null;
        }

        // Creates the Bakery authoring components needed to render only the screen visibility mask.
        internal static bool TrySetupDomeShadowMask(Renderer screenRenderer, LightVolumeManager manager, Vector3 center, Vector3 size, Vector3Int resolution, float cutoff, out UnityEngine.Object bakeryVolume, out string error) {
            bakeryVolume = null;
            error = null;
            if (!SupportsDomeShadowMask) {
                error = "This Bakery installation does not expose Bakery Light Mesh and Bakery Volume components.";
                return false;
            }
            if (screenRenderer == null || manager == null) {
                error = "Assign the dome screen renderer and Light Volume Manager first.";
                return false;
            }

            Component lightMesh = screenRenderer.GetComponent(BakeryLightMeshType);
            bool createdLightMesh = lightMesh == null;
            if (createdLightMesh) lightMesh = Undo.AddComponent(screenRenderer.gameObject, BakeryLightMeshType);
            if (lightMesh == null) {
                error = "Bakery Light Mesh could not be added to the dome renderer.";
                return false;
            }

            SerializedObject serializedLightMesh = new SerializedObject(lightMesh);
            if (createdLightMesh) {
                SetColor(serializedLightMesh, "color", Color.white);
                SetFloat(serializedLightMesh, "intensity", 1f);
                SetFloat(serializedLightMesh, "cutoff", Mathf.Max(cutoff, 0.1f));
                SetBool(serializedLightMesh, "selfShadow", true);
                SetBool(serializedLightMesh, "bakeToIndirect", false);
                SetBool(serializedLightMesh, "shadowmaskFalloff", false);
            }
            SetBool(serializedLightMesh, "shadowmask", true);
            serializedLightMesh.ApplyModifiedPropertiesWithoutUndo();
            LVUtils.MarkDirty(lightMesh);

            Light channelCarrier = screenRenderer.GetComponent<Light>();
            if (channelCarrier == null) {
                channelCarrier = Undo.AddComponent<Light>(screenRenderer.gameObject);
                channelCarrier.type = LightType.Point;
                channelCarrier.intensity = 0f;
                channelCarrier.range = Mathf.Max(cutoff, 0.1f);
                channelCarrier.cullingMask = 0;
                channelCarrier.shadows = LightShadows.None;
                channelCarrier.bounceIntensity = 0f;
                channelCarrier.lightmapBakeType = LightmapBakeType.Mixed;
                channelCarrier.hideFlags |= HideFlags.HideInInspector;
                EditorUtility.SetDirty(channelCarrier);
            } else if (channelCarrier.lightmapBakeType != LightmapBakeType.Mixed) {
                Undo.RecordObject(channelCarrier, "Prepare Bakery Screen Shadow Channel");
                channelCarrier.lightmapBakeType = LightmapBakeType.Mixed;
                EditorUtility.SetDirty(channelCarrier);
            }

            const string helperName = "Realtime Mesh Light - Bakery Shadow Volume";
            Transform helperTransform = manager.transform.Find(helperName);
            GameObject helper;
            if (helperTransform == null) {
                helper = new GameObject(helperName);
                Undo.RegisterCreatedObjectUndo(helper, "Create Bakery Screen Shadow Volume");
                helper.transform.SetParent(manager.transform, false);
            } else {
                helper = helperTransform.gameObject;
            }

            Component volume = helper.GetComponent(BakeryVolumeType);
            if (volume == null) volume = Undo.AddComponent(helper, BakeryVolumeType);
            if (volume == null) {
                error = "Bakery Volume could not be created for the realtime mesh light.";
                return false;
            }

            SerializedObject serializedVolume = new SerializedObject(volume);
            SetBounds(serializedVolume, "bounds", new Bounds(center, size));
            SetBool(serializedVolume, "enableBaking", true);
            SetBool(serializedVolume, "adaptiveRes", false);
            SetBool(serializedVolume, "denoise", true);
            SetBool(serializedVolume, "isGlobal", false);
            SetInt(serializedVolume, "resolutionX", Mathf.Max(resolution.x, 1));
            SetInt(serializedVolume, "resolutionY", Mathf.Max(resolution.y, 1));
            SetInt(serializedVolume, "resolutionZ", Mathf.Max(resolution.z, 1));
            SetEnum(serializedVolume, "encoding", 0);
            SetEnum(serializedVolume, "shadowmaskEncoding", 0);
            serializedVolume.ApplyModifiedPropertiesWithoutUndo();
            LVUtils.MarkDirty(volume);
            EditorSceneManager.MarkSceneDirty(manager.gameObject.scene);
            bakeryVolume = volume;
            error = createdLightMesh
                ? "Bakery Light Mesh and a matching Bakery Volume were created. Run Bakery in Shadowmask mode, then return here and import the mask."
                : "The existing Bakery Light Mesh and matching Bakery Volume were configured. Run Bakery in Shadowmask mode, then return here and import the mask.";
            return true;
        }

        // Reads Bakery's channel allocation after a successful shadowmask bake.
        internal static bool TryGetDomeShadowMaskChannel(Renderer screenRenderer, out int channel) {
            channel = -1;
            if (BakeryLightMeshType == null || screenRenderer == null) return false;
            Component lightMesh = screenRenderer.GetComponent(BakeryLightMeshType);
            FieldInfo channelField = lightMesh != null ? lightMesh.GetType().GetField("maskChannel", InstanceFields) : null;
            if (channelField == null || !(channelField.GetValue(lightMesh) is int value) || value < 0 || value > 3) return false;
            channel = value;
            return true;
        }

        // Finds a Bakery helper owned directly by the provided light volume.
        internal static bool TryFindOwnedVolume(LightVolumeInstance volume, out Component bakeryVolume) {
            bakeryVolume = null;
            if (BakeryVolumeType == null || volume == null) return false;

            Component[] candidates = volume.GetComponentsInChildren(BakeryVolumeType, true);
            for (int i = 0; i < candidates.Length; i++) {
                Component candidate = candidates[i];
                if (candidate == null || candidate.transform.parent != volume.transform) continue;
                if (bakeryVolume == null) {
                    bakeryVolume = candidate;
                    continue;
                }

                Debug.LogWarning($"[LightVolumes] Multiple direct Bakery Volume helpers found on {volume.gameObject.name}. Automatic Bakery setup was skipped.", volume);
                bakeryVolume = null;
                return false;
            }
            return true;
        }

        // Clears Bakery implicit probe and volume group references.
        internal static void ClearImplicitProbeGroups() {
            SetField(LightProbeGroupField, null, null);
            SetField(VolumeGroupField, null, null);
        }

        // Updates groups reused when Bakery skips geometry export; rebuilt groups are handled by the live watcher.
        internal static void ApplyStoredBitmasks(int volumeBitmask, int probeBitmask) {
            if (!SupportsRuntimeBitmasks) return;
            UnityEngine.Object[] storages = Resources.FindObjectsOfTypeAll(BakeryStorageType);
            for (int i = 0; i < storages.Length; i++) {
                Component storage = storages[i] as Component;
                if (storage == null || !storage.gameObject.scene.IsValid() || !storage.gameObject.scene.isLoaded
                    || !(ReadField(ImplicitGroupsField, storage) is IList groups)) continue;
                for (int j = 0; j < groups.Count; j++) {
                    UnityEngine.Object group = groups[j] as UnityEngine.Object;
                    if (group == null) continue;
                    if (group.name == "probes") SetGroupBitmask(group, probeBitmask);
                    else if (group.name == "volumes") SetGroupBitmask(group, volumeBitmask);
                }
            }
        }

        // Applies runtime volume and probe bitmasks to Bakery state.
        internal static bool TryApplyRuntimeBitmasks(int volumeBitmask, int probeBitmask) {
            object lightProbeGroup = ReadField(LightProbeGroupField, null);
            object volumeGroup = ReadField(VolumeGroupField, null);
            if (lightProbeGroup == null && volumeGroup == null) return false;
            bool applied = SetGroupBitmask(lightProbeGroup, probeBitmask);
            applied |= SetGroupBitmask(volumeGroup, volumeBitmask);
            return applied;
        }

        // Resolves a type from Bakery's asmdef or from the default assemblies used by legacy releases.
        private static Type ResolveType(string typeName, string assemblyName, string legacyAssemblyName) {
            try {
                return Type.GetType(typeName + ", " + assemblyName, false)
                    ?? Type.GetType(typeName + ", " + legacyAssemblyName, false);
            } catch {
                return null;
            }
        }

        // Bakery 1.96+ uses public static EventHandler events; 1.45 has no lifecycle events.
        private static void SetSubscription(EventInfo eventInfo, EventHandler callback, bool subscribe) {
            if (eventInfo?.EventHandlerType != typeof(EventHandler) || callback == null) return;
            try {
                if (subscribe) eventInfo.AddEventHandler(null, callback);
                else eventInfo.RemoveEventHandler(null, callback);
            } catch {
            }
        }

        // Reads a static boolean field value if available.
        private static bool ReadStaticBool(FieldInfo field) {
            return ReadField(field, null) is bool value && value;
        }

        private static bool IsRendererInstance(object renderer) {
            return renderer != null && BakeryRendererType != null && BakeryRendererType.IsInstanceOfType(renderer);
        }

        private static bool ReadInstanceBool(object target, FieldInfo field) {
            return ReadField(field, target) is bool value && value;
        }

        private static object ReadField(FieldInfo field, object target) {
            try {
                return field?.GetValue(target);
            } catch {
                return null;
            }
        }

        private static bool SetField(FieldInfo field, object target, object value) {
            if (field == null) return false;
            try {
                field.SetValue(target, value);
                return true;
            } catch {
                return false;
            }
        }

        // Reads a cached Texture3D field from a Bakery component.
        // Reads a Texture3D field by name, for Bakery fields without a cached FieldInfo.
        private static Texture3D ReadTexture3D(Component component, string fieldName) {
            return component == null ? null : component.GetType().GetField(fieldName, InstanceFields)?.GetValue(component) as Texture3D;
        }

        private static Texture3D ReadTexture3D(Component component, FieldInfo field) {
            return ReadField(field, component) as Texture3D;
        }

        // Sets a Bakery group's bitmask field.
        private static bool SetGroupBitmask(object group, int value) {
            return group != null && SetField(GroupBitmaskField, group, value);
        }

        // Writes a boolean serialized property if it exists.
        private static void SetBool(SerializedObject serialized, string name, bool value) {
            SerializedProperty property = serialized.FindProperty(name);
            if (property != null && property.propertyType == SerializedPropertyType.Boolean) property.boolValue = value;
        }

        // Writes an int serialized property if it exists.
        private static void SetInt(SerializedObject serialized, string name, int value) {
            SerializedProperty property = serialized.FindProperty(name);
            if (property != null && property.propertyType == SerializedPropertyType.Integer) property.intValue = value;
        }

        // Writes a float serialized property if it exists.
        private static void SetFloat(SerializedObject serialized, string name, float value) {
            SerializedProperty property = serialized.FindProperty(name);
            if (property != null) property.floatValue = value;
        }

        // Writes a color serialized property if it exists.
        private static void SetColor(SerializedObject serialized, string name, Color value) {
            SerializedProperty property = serialized.FindProperty(name);
            if (property != null) property.colorValue = value;
        }

        // Writes an enum serialized property if it exists.
        private static void SetEnum(SerializedObject serialized, string name, int value) {
            SerializedProperty property = serialized.FindProperty(name);
            if (property != null && property.propertyType == SerializedPropertyType.Enum) property.enumValueIndex = value;
        }

        // Writes a bounds serialized property if it exists.
        private static void SetBounds(SerializedObject serialized, string name, Bounds value) {
            SerializedProperty property = serialized.FindProperty(name);
            if (property != null && property.propertyType == SerializedPropertyType.Bounds) property.boundsValue = value;
        }
    }
}
