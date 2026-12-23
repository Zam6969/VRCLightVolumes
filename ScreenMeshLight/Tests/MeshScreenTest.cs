using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using VRCLightVolumes;
public static class MeshScreenTest {
 public static void Run(){

 var s=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
 var g=GameObject.CreatePrimitive(PrimitiveType.Quad);
 g.transform.localScale=new Vector3(4,2,1);
 var r=g.GetComponent<MeshRenderer>();
 string dir="Assets/Probe"+System.DateTime.Now.Ticks;
 System.IO.Directory.CreateDirectory(dir);AssetDatabase.Refresh();
 var tex=new RenderTexture(64,64,0);
 AssetDatabase.CreateAsset(tex,dir+"/Live.renderTexture");
 var m=new Material(Shader.Find("Unlit/Texture"));m.mainTexture=tex;AssetDatabase.CreateAsset(m,dir+"/Screen.mat");r.sharedMaterial=m;
 EditorSceneManager.SaveScene(s,dir+"/Test.unity");
 var w=ScriptableObject.CreateInstance<DomeMeshLightVolumeWizard>();w.SelectScreen(r);
 if(!w.InstallScreen())throw new System.Exception("Setup returned false");
 var mgr=Object.FindObjectOfType<LightVolumeManager>();var mat=((CustomRenderTexture)mgr.DynamicMeshLightTexture0).material;
 if(mat.GetTexture("_SourceTex")!=tex||mat.GetFloat("_EmitterCount")<2||r.sharedMaterial!=m||!r.enabled||!DomeMeshLightAtlasBridgeUtility.TryGetBridge(mgr,out var volume,out var bridge,out var target)||ShaderUtil.ShaderHasError(mat.shader)||ShaderUtil.ShaderHasError(bridge.shader))throw new System.Exception("Mesh light verification failed");
 var firstSide=mat.GetVector("_VolumeCenter").z;typeof(DomeMeshLightVolumeWizard).GetField("_flipSide",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(w,true);
 if(!w.InstallScreen()||firstSide*((CustomRenderTexture)mgr.DynamicMeshLightTexture0).material.GetVector("_VolumeCenter").z>=0||Object.FindObjectsOfType<LightVolumeManager>().Length!=1||Object.FindObjectsOfType<LightVolumeInstance>().Length!=1)throw new System.Exception("Rebuild failed");
 EditorSceneManager.SaveScene(s);Debug.Log("SCREEN_TEST_OK "+mat.GetFloat("_EmitterCount")+" emitters");Object.DestroyImmediate(w);
 }
}
