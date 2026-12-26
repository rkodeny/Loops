using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace LoopsComplete
{
    public static class LoopsInstaller
    {
        const string ScenePath = "Assets/Loops/Loops.unity";
        const string PreviousScenePath = "Assets/Loops/LoopsComplete.unity";

        [MenuItem("Loops/1. Create or Open Complete Game", false, 0)]
        public static void Create()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog("Loops","Stop Play mode first.","OK"); return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            // Preserve the GUID of a scene created by the previous package.
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath)==null &&
                AssetDatabase.LoadAssetAtPath<SceneAsset>(PreviousScenePath)!=null)
            {
                string error=AssetDatabase.MoveAsset(PreviousScenePath,ScenePath);
                if (!string.IsNullOrEmpty(error))
                {
                    EditorUtility.DisplayDialog("Loops","Could not rename existing scene: "+error,"OK");
                    return;
                }
            }
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath)!=null)
            {
                EditorSceneManager.OpenScene(ScenePath);
                Selection.activeGameObject=UnityEngine.Object.FindAnyObjectByType<LoopsGame>()?.gameObject;
                return;
            }
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var root=new GameObject("LOOPS / Complete Game");
            var game=root.AddComponent<LoopsGame>();
            var ser=new SerializedObject(game);
            ser.FindProperty("urpShader").objectReferenceValue=Shader.Find("Universal Render Pipeline/Lit");
            ser.FindProperty("builtInShader").objectReferenceValue=Shader.Find("Standard");
            ser.ApplyModifiedPropertiesWithoutUndo();
            if (!EditorSceneManager.SaveScene(scene,ScenePath))
            {
                EditorUtility.DisplayDialog("Loops","The new game scene could not be saved.","OK"); return;
            }
            AssetDatabase.SaveAssets();
            Selection.activeGameObject=root;
            EditorUtility.DisplayDialog("Loops is ready",
                "Press Play, open the Game tab, and choose BEGIN EXPEDITION.\n\nThe station is generated when Play starts. Your original Prototype scene has not been modified.","OK");
        }

        [MenuItem("Loops/2. Validate Maps and Learning", false, 1)]
        public static void Validate()
        {
            int count=0;
            foreach(var m in Mission.Campaign)
            {
                // Exact player BFS on (cell,circuit mask), preserving circuit-dependent gates.
                var seen=new HashSet<int>(); var queue=new Queue<int>();
                int start=m.StartPlayer*4; seen.Add(start);queue.Enqueue(start);
                bool playerCanFinish=false;
                while(queue.Count>0)
                {
                    int k=queue.Dequeue(), p=k/4,mask=k%4;
                    if(p==m.Exit && (mask&m.Required)==m.Required) { playerCanFinish=true; break; }
                    for(int a=0;a<4;a++)
                    {
                        int n=m.Move(p,a,mask,false);
                        if(m.Tile(n)=='H') n=m.StartPlayer;
                        int next=n*4+m.CircuitMask(n,mask);
                        if(seen.Add(next)) queue.Enqueue(next);
                    }
                }
                if(!playerCanFinish) throw new InvalidOperationException("Player cannot finish: "+m.Name);
                // Exact robot reachability with all mission circuits powered.
                var reachable=new HashSet<int>(); var robotQueue=new Queue<int>();
                reachable.Add(m.StartRobot);robotQueue.Enqueue(m.StartRobot);
                while(robotQueue.Count>0)
                {
                    int p=robotQueue.Dequeue();
                    for(int a=0;a<4;a++)
                    {
                        int n=m.Move(p,a,m.Required,true);
                        if(m.Tile(n)=='H') n=m.StartRobot;
                        if(reachable.Add(n)) robotQueue.Enqueue(n);
                    }
                }
                if(!reachable.Contains(m.Switch)) throw new InvalidOperationException("Robot cannot finish: "+m.Name);
                var q=new QAgent(m,127);
                for(int i=0;i<120;i++) q.Rollout(m.Required,160,true);
                var learned=new QAgent(m,8123);
                Array.Copy(q.Values,learned.Values,q.Values.Length);
                var random=new QAgent(m,8123);
                int wins=0,randomWins=0;
                for(int i=0;i<30;i++)
                {
                    if(learned.Rollout(m.Required,160,false,false,true).Success) wins++;
                    if(random.Rollout(m.Required,160,false,true).Success) randomWins++;
                }
                Debug.Log(m.Name+": map solvable; 120 training rehearsals; frozen Q "+wins+"/30; random "+randomWins+"/30 (seeded demonstration).");
                count++;
            }
            EditorUtility.DisplayDialog("Loops validation",count+" maps validated. Open Console for seeded Q-learning comparisons. This validates discrete game logic, not visual presentation.","OK");
        }

        [MenuItem("Loops/3. Build macOS App", false, 2)]
        public static void BuildMac()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode) { EditorUtility.DisplayDialog("Loops","Stop Play mode first.","OK");return; }
            if(AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath)==null) { EditorUtility.DisplayDialog("Loops","Choose Loops > Create or Open Complete Game first.","OK");return; }
            if(!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone,BuildTarget.StandaloneOSX))
            { EditorUtility.DisplayDialog("Loops","Install macOS Build Support for this Editor version in Unity Hub.","OK");return; }
            string folder=EditorUtility.OpenFolderPanel("Choose a folder for Loops.app","","");
            if(string.IsNullOrEmpty(folder)) return;
            string output=Path.Combine(folder,"Loops.app");
            if(Directory.Exists(output) && !EditorUtility.DisplayDialog("Replace existing Loops.app?","A Loops.app already exists in this folder.","Replace","Cancel")) return;
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes=new[]{ScenePath}, locationPathName=output, target=BuildTarget.StandaloneOSX,
                options=BuildOptions.None });
            EditorUtility.DisplayDialog("Loops build",report.summary.result==BuildResult.Succeeded?
                "Built "+output:"Build did not succeed. Check the Console for details.","OK");
        }
    }
}
