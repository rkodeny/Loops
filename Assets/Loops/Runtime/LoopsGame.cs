using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace LoopsComplete
{
    // A self-contained scene: all environment models, lighting and HUD are generated
    // locally at runtime. The project has no asset-store or ML-Agents dependencies.
    public sealed class LoopsGame : MonoBehaviour
    {
        enum ScreenMode { Title, Brief, Playing, Paused, Cleared, Ending }
        ScreenMode mode;
        Mission map;
        QAgent agent;
        int level, player, robot, circuits, loop, decisions, hazards;
        float clock, reward, playerWait, robotWait, noticeUntil;
        bool powered;
        string notice = "", benchmark = "Not measured yet.";
        readonly EpisodeLog[] live = new EpisodeLog[4];
        readonly EpisodeLog[] rehearsal = new EpisodeLog[4];
        readonly EpisodeLog[] randomEval = new EpisodeLog[4];
        readonly EpisodeLog[] greedyEval = new EpisodeLog[4];
        readonly Dictionary<int, GameObject> gates = new Dictionary<int, GameObject>();
        readonly Dictionary<int, Renderer> pads = new Dictionary<int, Renderer>();
        GameObject world, playerModel, robotModel, exitBarrier;
        Camera view;
        [SerializeField] private Shader urpShader;
        [SerializeField] private Shader builtInShader;
        Material metal, wall, trim, blue, cyan, amber, green, red, white, dark, muted;
        Material[] floor;
        Texture2D pixel;
        GUIStyle header, subhead, label, small, button, centered, detail;
        Color ink = new Color(.75f,.87f,.93f);
        Color accent = new Color(.21f,.93f,.9f);
        Color gold = new Color(1f,.68f,.24f);
        const string KeyPrefix = "LoopsComplete_1_";

        [Serializable] sealed class SavedBrain { public int decisions; public float[] values; }

        void Start()
        {
            Application.targetFrameRate = 60;
            for (int i = 0; i < 4; i++) { live[i] = new EpisodeLog(); rehearsal[i] = new EpisodeLog(); randomEval[i] = new EpisodeLog(); greedyEval[i] = new EpisodeLog(); }
            BuildMaterials();
            BuildCamera();
            LoadMission(0);
            mode = ScreenMode.Title;
        }

        void BuildMaterials()
        {
            metal = Mat("Graphite alloy", new Color(.13f,.2f,.28f));
            wall = Mat("Bulkhead", new Color(.17f,.23f,.33f));
            trim = Mat("Titanium trim", new Color(.31f,.41f,.48f));
            blue = Mat("Human suit", new Color(.13f,.37f,.8f), .2f);
            cyan = Mat("ECHO cyan", new Color(.04f,.86f,.9f), .6f);
            amber = Mat("Circuit amber", new Color(1f,.55f,.09f), .5f);
            green = Mat("Online green", new Color(.1f,.92f,.42f), .55f);
            red = Mat("Fracture magenta", new Color(.91f,.09f,.25f), .5f);
            white = Mat("Ceramic", new Color(.81f,.88f,.94f));
            dark = Mat("Deep space", new Color(.025f,.045f,.075f));
            muted = Mat("Inactive pad", new Color(.05f,.24f,.29f), .12f);
            floor = new[] { Mat("Deck A",new Color(.105f,.15f,.2f)), Mat("Deck B",new Color(.125f,.18f,.23f)) };
        }

        Material Mat(string name, Color color, float emissive = 0f)
        {
            Shader shader = urpShader != null ? urpShader : Shader.Find("Universal Render Pipeline/Lit");
            var rp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            if (rp == null || shader == null) shader = builtInShader != null ? builtInShader : Shader.Find("Standard");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            Material m = new Material(shader); m.name = name;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Color")) m.SetColor("_Color", color);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", .3f);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", .15f);
            if (emissive > 0 && m.HasProperty("_EmissionColor"))
            {
                m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", color * emissive);
            }
            return m;
        }

        void BuildCamera()
        {
            var cameraObject = new GameObject("Loops camera");
            cameraObject.tag = "MainCamera";
            view = cameraObject.AddComponent<Camera>();
            view.transform.position = new Vector3(0, 15f, -9f);
            view.transform.LookAt(Vector3.zero);
            view.orthographic = true; view.orthographicSize = 6.9f;
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = new Color(.012f,.02f,.045f);
            view.nearClipPlane = .1f; view.farClipPlane = 70f;
            cameraObject.AddComponent<AudioListener>();

            RenderSettings.ambientLight = new Color(.48f,.55f,.68f);
            var lightObject = new GameObject("Station key light");
            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(.82f,.91f,1f);
            light.intensity = 1.2f; light.shadows = LightShadows.None;
            lightObject.transform.rotation = Quaternion.Euler(52f,-32f,0);
            var fillObject = new GameObject("Station fill");
            var fill = fillObject.AddComponent<Light>();
            fill.type = LightType.Directional; fill.color = new Color(.2f,.5f,.85f);
            fill.intensity = .35f; fill.shadows = LightShadows.None;
            fillObject.transform.rotation = Quaternion.Euler(30f,140f,0);
        }

        Vector3 At(int i, float y = 0f)
        { return new Vector3(i % map.Width - (map.Width-1)*.5f, y, (map.Height-1)*.5f - i/map.Width); }

        GameObject Part(string name, PrimitiveType type, Transform parent, Vector3 pos, Vector3 scale, Material material)
        {
            var g = GameObject.CreatePrimitive(type);
            g.name = name; g.transform.SetParent(parent, false);
            g.transform.localPosition = pos; g.transform.localScale = scale;
            g.GetComponent<Renderer>().sharedMaterial = material;
            var collider = g.GetComponent<Collider>(); if (collider != null) Destroy(collider);
            return g;
        }
        GameObject Group(string name, Transform parent, Vector3 pos)
        {
            var g = new GameObject(name); g.transform.SetParent(parent,false); g.transform.localPosition=pos; return g;
        }

        void BuildWorld()
        {
            if (world != null) { world.SetActive(false); Destroy(world); }
            world = new GameObject("Loops / " + map.Name);
            gates.Clear(); pads.Clear();
            Part("Hull foundation", PrimitiveType.Cube,world.transform,new Vector3(0,-.25f,0),
                new Vector3(map.Width+.35f,.4f,map.Height+.35f), metal);
            for (int i = 0; i < map.Size; i++)
            {
                Vector3 p = At(i);
                char t = map.Tile(i);
                Part("Deck",PrimitiveType.Cube,world.transform,p+new Vector3(0,-.075f,0),new Vector3(.965f,.15f,.965f), floor[(i%map.Width+i/map.Width)&1]);
                if (t == '#')
                {
                    Part("Bulkhead",PrimitiveType.Cube,world.transform,p+new Vector3(0,.45f,0),new Vector3(.94f,.9f,.94f),wall);
                    Part("Hull stripe",PrimitiveType.Cube,world.transform,p+new Vector3(0,.92f,0),new Vector3(.85f,.035f,.85f),trim);
                }
                else if (t=='1' || t=='2')
                {
                    var g=Group("Circuit gate "+t,world.transform,p);
                    Part("Security bulkhead",PrimitiveType.Cube,g.transform,new Vector3(0,.5f,0),new Vector3(.93f,1f,.93f),wall);
                    Part("Gate lamp",PrimitiveType.Cube,g.transform,new Vector3(0,1.03f,0),new Vector3(.7f,.06f,.7f),amber);
                    gates[i]=g;
                }
                else if (t=='A' || t=='B' || t=='S' || t=='E')
                {
                    Material mat = t=='S'?cyan:t=='E'?muted:amber;
                    var pad = Part(t=='S'?"Robot switch":t=='E'?"Exit": "Circuit "+t,PrimitiveType.Cylinder,world.transform,p+new Vector3(0,.065f,0),new Vector3(.76f,.065f,.76f),mat);
                    pads[i]=pad.GetComponent<Renderer>();
                    Part("Pad inset",PrimitiveType.Cylinder,world.transform,p+new Vector3(0,.132f,0),new Vector3(.32f,.012f,.32f),dark);
                }
                else if (t=='H')
                {
                    Part("Temporal fracture",PrimitiveType.Cube,world.transform,p+new Vector3(0,.035f,0),new Vector3(.8f,.07f,.8f),red);
                    Part("Fracture crystal",PrimitiveType.Sphere,world.transform,p+new Vector3(0,.2f,0),new Vector3(.2f,.34f,.2f),red);
                }
                else if (t=='p' || t=='r')
                {
                    Part("Access lane",PrimitiveType.Cube,world.transform,p+new Vector3(0,.025f,0),new Vector3(.82f,.05f,.82f),t=='p'?blue:cyan);
                }
            }
            // No collider geometry is used as collision authority; the discrete map is.
            var exitP=At(map.Exit);
            exitBarrier=Group("Exit field",world.transform,exitP);
            Part("Locked exit field",PrimitiveType.Cube,exitBarrier.transform,new Vector3(0,.38f,0),new Vector3(.85f,.75f,.14f),red);

            playerModel=Group("YOU / explorer",world.transform,At(player));
            Part("Suit",PrimitiveType.Capsule,playerModel.transform,new Vector3(0,.55f,0),new Vector3(.43f,.5f,.43f),blue);
            Part("Helmet",PrimitiveType.Sphere,playerModel.transform,new Vector3(0,1f,0),new Vector3(.5f,.5f,.5f),white);
            Part("Visor",PrimitiveType.Cube,playerModel.transform,new Vector3(0,1.01f,-.22f),new Vector3(.28f,.16f,.09f),cyan);
            Part("Backpack",PrimitiveType.Cube,playerModel.transform,new Vector3(0,.58f,.21f),new Vector3(.32f,.38f,.19f),trim);
            Part("Player marker",PrimitiveType.Cylinder,playerModel.transform,new Vector3(0,.025f,0),new Vector3(.65f,.025f,.65f),blue);

            robotModel=Group("ECHO / Q-learning agent",world.transform,At(robot));
            Part("Chassis",PrimitiveType.Cube,robotModel.transform,new Vector3(0,.36f,0),new Vector3(.55f,.42f,.55f),white);
            Part("Sensor head",PrimitiveType.Cube,robotModel.transform,new Vector3(0,.66f,0),new Vector3(.42f,.22f,.42f),metal);
            Part("Sensor eye",PrimitiveType.Cube,robotModel.transform,new Vector3(0,.66f,-.218f),new Vector3(.26f,.09f,.035f),cyan);
            Part("Antenna",PrimitiveType.Cylinder,robotModel.transform,new Vector3(0,.83f,0),new Vector3(.04f,.12f,.04f),trim);
            Part("Antenna tip",PrimitiveType.Sphere,robotModel.transform,new Vector3(0,.95f,0),new Vector3(.09f,.09f,.09f),cyan);
            Part("Robot marker",PrimitiveType.Cylinder,robotModel.transform,new Vector3(0,.025f,0),new Vector3(.65f,.025f,.65f),cyan);
            UpdateVisuals(true);
        }

        void LoadMission(int index)
        {
            level=Mathf.Clamp(index,0,Mission.Campaign.Length-1); map=Mission.Campaign[level];
            agent=new QAgent(map, Environment.TickCount ^ ((level+1)*7919));
            LoadBrain();
            loop=1; player=map.StartPlayer; robot=map.StartRobot; circuits=0; clock=map.Seconds;
            powered=false; decisions=0; reward=0; hazards=0; playerWait=robotWait=0;
            benchmark="Not measured yet."; notice="";
            BuildWorld(); mode=ScreenMode.Brief;
        }

        void LoadBrain()
        {
            try
            {
                string json=PlayerPrefs.GetString(KeyPrefix+"brain_"+level,"");
                if (string.IsNullOrEmpty(json)) return;
                var s=JsonUtility.FromJson<SavedBrain>(json);
                if (s!=null && s.values!=null && s.values.Length==agent.Values.Length)
                {
                    bool valid=true; foreach(float v in s.values) if(float.IsNaN(v)||float.IsInfinity(v)) { valid=false; break; }
                    if(valid) { Array.Copy(s.values,agent.Values,s.values.Length); agent.Decisions=Math.Max(0,s.decisions); }
                }
            }
            catch(Exception e) { Debug.LogWarning("Loops memory could not load: "+e.Message); }
        }
        void SaveBrain()
        {
            if(agent==null) return;
            PlayerPrefs.SetString(KeyPrefix+"brain_"+level,JsonUtility.ToJson(new SavedBrain { values=agent.Values,decisions=agent.Decisions }));
            PlayerPrefs.Save();
        }
        void OnApplicationQuit() { SaveBrain(); }

        void Update()
        {
            if (view != null)
            {
                float aspect = (float)Screen.width / Mathf.Max(1,Screen.height);
                view.orthographicSize = Mathf.Max(6.3f,7.25f/Mathf.Max(.5f,aspect));
            }
            if (mode==ScreenMode.Title)
            {
                if (!showErase && Pressed(KeyCode.Return)) LoadMission(0);
                return;
            }
            if (mode==ScreenMode.Brief)
            {
                if (Pressed(KeyCode.Return)||Pressed(KeyCode.Space)) mode=ScreenMode.Playing;
                return;
            }
            if (mode==ScreenMode.Cleared)
            {
                if (Pressed(KeyCode.Return)) Advance();
                return;
            }
            if (mode==ScreenMode.Ending)
            {
                if (Pressed(KeyCode.Return)) mode=ScreenMode.Title;
                return;
            }
            if (Pressed(KeyCode.Escape))
            {
                mode=mode==ScreenMode.Playing?ScreenMode.Paused:ScreenMode.Playing;
                return;
            }
            if (mode!=ScreenMode.Playing) return;
            if (Pressed(KeyCode.T)) { Rehearse(); return; }
            if (Pressed(KeyCode.B)) { Benchmark(); return; }
            if (Pressed(KeyCode.F6)) Export();
            if (Pressed(KeyCode.R)) { ResetLoop("Manual rewind"); return; }

            float dt=Mathf.Min(Time.deltaTime,.1f);
            clock-=dt;
            if (clock<=0f) { ResetLoop("Time fracture. Memory retained."); return; }
            playerWait-=dt; robotWait-=dt;

            int action=Direction();
            if (action>=0 && playerWait<=0f)
            {
                playerWait=.15f;
                player=map.Move(player,action,circuits,false);
                if (map.Tile(player)=='H')
                {
                    player=map.StartPlayer; clock=Mathf.Max(.1f,clock-4f); Notify("Temporal fracture: -4 seconds.");
                }
                int nextMask=map.CircuitMask(player,circuits);
                if(nextMask!=circuits) { circuits=nextMask; Notify("Circuit restored. Bulkhead released."); }
                Face(playerModel,action);
            }

            if (!powered && robotWait<=0f)
            {
                robotWait=.12f;
                int before=robot;
                StepResult result=agent.Act(robot,circuits);
                robot=result.Position; reward+=result.Reward; decisions++;
                if(result.Hazard) hazards++;
                if(robot!=before)
                {
                    int dx=robot%map.Width-before%map.Width;
                    int dy=robot/map.Width-before/map.Width;
                    if(Mathf.Abs(dx)+Mathf.Abs(dy)==1) Face(robotModel,dx>0?3:dx<0?2:dy>0?1:0);
                }
                if(result.Success) { powered=true; Notify("ECHO reached the terminal. Escape now."); SaveBrain(); }
            }
            UpdateVisuals(false);
            if (powered && (circuits&map.Required)==map.Required && player==map.Exit)
            {
                FinishEpisode();
                SaveBrain();
                int next=Mathf.Min(Mission.Campaign.Length-1,level+1);
                PlayerPrefs.SetInt(KeyPrefix+"unlocked",Mathf.Max(next,PlayerPrefs.GetInt(KeyPrefix+"unlocked",0)));
                PlayerPrefs.Save();
                mode=ScreenMode.Cleared;
            }
        }

        void Face(GameObject obj,int action)
        {
            float yaw=action==0?180f:action==1?0f:action==2?90f:270f;
            obj.transform.rotation=Quaternion.Euler(0,yaw,0);
        }
        void UpdateVisuals(bool instant)
        {
            if (playerModel==null || robotModel==null) return;
            float blend=instant?1f:1f-Mathf.Exp(-28f*Time.deltaTime);
            playerModel.transform.position=Vector3.Lerp(playerModel.transform.position,At(player),blend);
            robotModel.transform.position=Vector3.Lerp(robotModel.transform.position,At(robot),blend);
            foreach(var pair in gates)
            {
                bool open=map.CanEnter(pair.Key,circuits,true);
                if(pair.Value.activeSelf==open) pair.Value.SetActive(!open);
            }
            foreach(var pair in pads)
            {
                char t=map.Tile(pair.Key); Material m= t=='A'?((circuits&1)!=0?green:amber):
                    t=='B'?((circuits&2)!=0?green:amber):t=='S'?(powered?green:cyan):
                    (powered && (circuits&map.Required)==map.Required?green:muted);
                if(pair.Value.sharedMaterial!=m) pair.Value.sharedMaterial=m;
            }
            bool exitOpen=powered && (circuits&map.Required)==map.Required;
            if(exitBarrier.activeSelf==exitOpen) exitBarrier.SetActive(!exitOpen);
        }

        void FinishEpisode()
        {
            // Record one live attempt, whether the player escaped or time expired.
            var result=new EpisodeResult(powered,decisions,reward);
            live[level].Results.Add(result);
            Debug.Log("Loops / "+map.Name+" / live episode "+loop+" / robot success="+powered+" / decisions="+decisions+" / reward="+reward.ToString("F2"));
        }
        void ResetLoop(string message)
        {
            FinishEpisode(); SaveBrain();
            loop++; player=map.StartPlayer; robot=map.StartRobot; circuits=0;
            clock=map.Seconds; powered=false; decisions=0; reward=0; hazards=0; playerWait=robotWait=0;
            UpdateVisuals(true); Notify(message);
        }

        // Optional in-fiction rehearsal: learn with circuits already active, not a scripted route.
        void Rehearse()
        {
            const int count=60, cap=160;
            int wins=0;
            for (int i=0;i<count;i++) { var r=agent.Rollout(map.Required,cap,true); rehearsal[level].Results.Add(r); if(r.Success) wins++; }
            SaveBrain();
            Notify("60 simulator rehearsals: "+wins+" reached the terminal. ECHO memory saved.");
        }
        void Benchmark()
        {
            const int count=50, cap=160;
            var random=new QAgent(map,8123);
            var frozen=new QAgent(map,8123);
            Array.Copy(agent.Values,frozen.Values,agent.Values.Length);
            int rw=0,qw=0; float rsteps=0,qsteps=0;
            for(int i=0;i<count;i++)
            {
                var r=random.Rollout(map.Required,cap,false,true); randomEval[level].Results.Add(r);
                var q=frozen.Rollout(map.Required,cap,false,false,true); greedyEval[level].Results.Add(q);
                if(r.Success) rw++; if(q.Success) qw++;
                rsteps+=r.Steps; qsteps+=q.Steps;
            }
            benchmark=string.Format("Frozen Q: {0}% ({1:F1} steps) | random: {2}% ({3:F1} steps)",qw*2,qsteps/count,rw*2,rsteps/count);
            Notify(benchmark);
            Debug.Log("Loops benchmark: "+benchmark+" / 50 trials per policy, 160-step cap, completed circuits, no updates.");
        }
        void Notify(string text) { notice=text; noticeUntil=Time.unscaledTime+4.5f; }

        void Export()
        {
            try
            {
                var csv=new StringBuilder("mission,mode,episode,success,steps,reward\n");
                for(int l=0;l<4;l++)
                {
                    AppendRows(csv,live[l],l,"live"); AppendRows(csv,rehearsal[l],l,"rehearsal");
                    AppendRows(csv,randomEval[l],l,"random_frozen"); AppendRows(csv,greedyEval[l],l,"q_frozen");
                }
                string path=Path.Combine(Application.persistentDataPath,"loops_metrics_"+DateTime.Now.ToString("yyyyMMdd_HHmmss")+".csv");
                File.WriteAllText(path,csv.ToString()); Debug.Log("Loops metrics exported: "+path); Notify("CSV saved. See the Unity Console for its location.");
            }
            catch(Exception e) { Notify("CSV export failed. See Console."); Debug.LogWarning(e.Message); }
        }
        void AppendRows(StringBuilder b,EpisodeLog log,int l,string label)
        {
            string s=log.Csv("mission_"+(l+1),label); int nl=s.IndexOf('\n'); b.Append(s.Substring(nl+1));
        }

        void Advance()
        {
            if(level+1>=Mission.Campaign.Length) { mode=ScreenMode.Ending; return; }
            LoadMission(level+1);
        }

        int Direction()
        {
#if ENABLE_INPUT_SYSTEM
            var k=Keyboard.current; if(k==null) return -1;
            if(k.wKey.isPressed||k.upArrowKey.isPressed) return 0;
            if(k.sKey.isPressed||k.downArrowKey.isPressed) return 1;
            if(k.aKey.isPressed||k.leftArrowKey.isPressed) return 2;
            if(k.dKey.isPressed||k.rightArrowKey.isPressed) return 3;
#else
            if(Input.GetKey(KeyCode.W)||Input.GetKey(KeyCode.UpArrow)) return 0;
            if(Input.GetKey(KeyCode.S)||Input.GetKey(KeyCode.DownArrow)) return 1;
            if(Input.GetKey(KeyCode.A)||Input.GetKey(KeyCode.LeftArrow)) return 2;
            if(Input.GetKey(KeyCode.D)||Input.GetKey(KeyCode.RightArrow)) return 3;
#endif
            return -1;
        }
        bool Pressed(KeyCode key)
        {
#if ENABLE_INPUT_SYSTEM
            var k=Keyboard.current; if(k==null) return false;
            switch(key)
            {
                case KeyCode.Return:return k.enterKey.wasPressedThisFrame;
                case KeyCode.Space:return k.spaceKey.wasPressedThisFrame;
                case KeyCode.Escape:return k.escapeKey.wasPressedThisFrame;
                case KeyCode.T:return k.tKey.wasPressedThisFrame;
                case KeyCode.B:return k.bKey.wasPressedThisFrame;
                case KeyCode.R:return k.rKey.wasPressedThisFrame;
                case KeyCode.F6:return k.f6Key.wasPressedThisFrame;
                default:return false;
            }
#else
            return Input.GetKeyDown(key);
#endif
        }

        // Layout uses a scaled 1280x720 virtual canvas so Unity editor and standalone
        // builds share a readable UI even on smaller displays.
        void Styles()
        {
            if(pixel==null) { pixel=new Texture2D(1,1); pixel.SetPixel(0,0,Color.white); pixel.Apply(); }
            if(header!=null) return;
            header=Style(42,FontStyle.Bold,accent);
            subhead=Style(24,FontStyle.Bold,Color.white);
            label=Style(17,FontStyle.Normal,ink);
            small=Style(13,FontStyle.Normal,new Color(.54f,.7f,.79f));
            centered=Style(17,FontStyle.Bold,accent); centered.alignment=TextAnchor.MiddleCenter;
            detail=Style(18,FontStyle.Normal,ink); detail.wordWrap=true;
            button=new GUIStyle(GUI.skin.button); button.fontSize=17; button.fontStyle=FontStyle.Bold;
            button.normal.textColor=accent; button.hover.textColor=Color.white; button.active.textColor=gold;
        }
        GUIStyle Style(int size,FontStyle font,Color color)
        {
            var s=new GUIStyle(GUI.skin.label); s.fontSize=size; s.fontStyle=font; s.normal.textColor=color; return s;
        }
        void Box(Rect r,Color color)
        {
            Color old=GUI.color; GUI.color=color; GUI.DrawTexture(r,pixel); GUI.color=old;
        }
        void Panel(Rect r)
        {
            Box(r,new Color(.012f,.035f,.065f,.97f));
            Box(new Rect(r.x,r.y,r.width,2),accent); Box(new Rect(r.x,r.yMax-1,r.width,1),new Color(.12f,.4f,.5f));
        }

        void OnGUI()
        {
            Styles(); float scale=Mathf.Max(.1f,Mathf.Min(Screen.width/1280f,Screen.height/720f));
            Matrix4x4 old=GUI.matrix;
            GUI.matrix=Matrix4x4.TRS(new Vector3((Screen.width-1280*scale)*.5f,(Screen.height-720*scale)*.5f,0),Quaternion.identity,new Vector3(scale,scale,1));
            if(mode==ScreenMode.Title) TitleGUI();
            else
            {
                HUD();
                if(mode==ScreenMode.Brief) BriefGUI();
                else if(mode==ScreenMode.Paused) PauseGUI();
                else if(mode==ScreenMode.Cleared) ClearGUI();
                else if(mode==ScreenMode.Ending) EndGUI();
            }
            GUI.matrix=old;
        }

        void HUD()
        {
            Panel(new Rect(12,12,1256,86));
            GUI.Label(new Rect(26,20,400,40),map.Name,subhead);
            GUI.Label(new Rect(26,57,410,25),"YOU + ECHO     •     LOOP "+loop+"     •     "+(level+1)+"/4",small);
            var timerStyle=Style(30,FontStyle.Bold,clock<10?gold:accent);
            GUI.Label(new Rect(560,18,210,42),Mathf.CeilToInt(clock).ToString("00")+"s",timerStyle);
            Box(new Rect(530,67,220,7),new Color(.15f,.2f,.27f));
            Box(new Rect(530,67,220*Mathf.Clamp01(clock/map.Seconds),7),clock<10?gold:accent);
            GUI.Label(new Rect(785,26,460,30),powered?"ECHO: TERMINAL ONLINE":"ECHO: LEARNING",subhead);
            string circuitText=map.Required==0?"No circuits required":
                (((map.Required&1)!=0)?"A "+((circuits&1)!=0?"ON":"OFF")+"   ":"")+
                (((map.Required&2)!=0)?"B "+((circuits&2)!=0?"ON":"OFF"):"");
            GUI.Label(new Rect(785,58,470,25),circuitText+"  •  ε "+agent.Epsilon.ToString("F2"),small);

            Panel(new Rect(12,611,1256,97));
            GUI.Label(new Rect(27,618,1230,24),"Move: WASD / arrows   |   Rewind: R   |   Rehearse: T   |   Benchmark: B   |   Export: F6   |   Pause: Esc",label);
            GUI.Label(new Rect(27,645,1200,24),"Amber: player circuits    Cyan: ECHO terminal    Green: online    Red: fracture/locked exit",small);
            var log=live[level]; int n=log.Results.Count; int recent=Math.Min(n,10);
            string recentText=recent==0?"—":(100f*log.RecentWins(10)/recent).ToString("F0")+"%";
            GUI.Label(new Rect(27,673,1220,26),"Live attempts "+n+"  |  recent robot success "+recentText+"  |  lifetime decisions "+agent.Decisions+
                "  |  current reward "+reward.ToString("F1")+"  |  current decisions "+decisions,small);
            if(Time.unscaledTime<noticeUntil && mode==ScreenMode.Playing)
            {
                Panel(new Rect(220,110,840,48)); GUI.Label(new Rect(228,111,824,46),notice,centered);
            }
        }

        void Shade() { Box(new Rect(0,0,1280,720),new Color(.005f,.012f,.028f,.77f)); }
        void TitleGUI()
        {
            Shade(); Panel(new Rect(330,115,620,490));
            GUI.Label(new Rect(364,145,540,68),"L O O P S",header);
            GUI.Label(new Rect(366,214,550,44),"THE WORLD RESETS. ECHO REMEMBERS.",subhead);
            GUI.Label(new Rect(366,266,548,91),"A time-fractured orbital station. A learning robot. Four increasingly dangerous cooperative puzzles. Help ECHO discover the way out.",detail);
            GUI.enabled=!showErase;
            if(GUI.Button(new Rect(366,364,548,48),"BEGIN EXPEDITION   [ENTER]",button)) LoadMission(0);
            int unlocked=Mathf.Clamp(PlayerPrefs.GetInt(KeyPrefix+"unlocked",0),0,3);
            if(unlocked>0 && GUI.Button(new Rect(366,418,548,44),"CONTINUE FROM MISSION "+(unlocked+1),button)) LoadMission(unlocked);
            if(GUI.Button(new Rect(366,476,548,40),"ERASE ECHO MEMORY & RESET CAMPAIGN",button))
                showErase=true;
            GUI.Label(new Rect(366,530,548,40),"Original Q-learning • local saved brain • low-poly Unity edition",small);
            GUI.enabled=true;
            if(showErase)
            {
                Panel(new Rect(392,316,496,195));
                GUI.Label(new Rect(410,330,450,45),"Forget all learned policies?",subhead);
                GUI.Label(new Rect(410,379,450,45),"This clears Loops memory and mission progress.",detail);
                if(GUI.Button(new Rect(410,440,210,45),"CANCEL",button)) showErase=false;
                if(GUI.Button(new Rect(640,440,228,45),"ERASE",button))
                {
                    for(int i=0;i<4;i++) PlayerPrefs.DeleteKey(KeyPrefix+"brain_"+i);
                    PlayerPrefs.DeleteKey(KeyPrefix+"unlocked"); PlayerPrefs.Save();
                    agent=null; showErase=false; LoadMission(0); mode=ScreenMode.Title;
                }
            }
        }
        bool showErase;

        void BriefGUI()
        {
            Shade(); Panel(new Rect(308,175,664,350));
            GUI.Label(new Rect(337,196,610,52),map.Name,subhead);
            GUI.Label(new Rect(337,256,606,124),map.Brief,detail);
            GUI.Label(new Rect(337,379,606,45),"Time per loop: "+map.Seconds+"s. ECHO remembers after each reset.",label);
            if(GUI.Button(new Rect(337,442,606,54),"ENTER STATION   [ENTER]",button)) mode=ScreenMode.Playing;
        }
        void PauseGUI()
        {
            Shade(); Panel(new Rect(330,153,620,405));
            GUI.Label(new Rect(360,177,560,55),"SIGNAL PAUSED",header);
            GUI.Label(new Rect(360,240,570,58),Time.unscaledTime<noticeUntil?notice:benchmark,detail);
            if(GUI.Button(new Rect(360,310,560,45),"RESUME",button)) mode=ScreenMode.Playing;
            if(GUI.Button(new Rect(360,362,560,45),"TRAIN 60 REHEARSALS (CIRCUITS ON)",button)) Rehearse();
            if(GUI.Button(new Rect(360,414,274,45),"RUN BENCHMARK",button)) Benchmark();
            if(GUI.Button(new Rect(646,414,274,45),"EXPORT METRICS",button)) Export();
            if(GUI.Button(new Rect(360,477,560,45),"RETURN TO TITLE (MEMORY SAVED)",button)) { SaveBrain(); mode=ScreenMode.Title; }
        }
        void ClearGUI()
        {
            Shade(); Panel(new Rect(330,192,620,330));
            GUI.Label(new Rect(360,216,560,68),"MISSION COMPLETE",header);
            GUI.Label(new Rect(360,290,560,47),"ECHO and you escaped the loop.",subhead);
            GUI.Label(new Rect(360,345,560,40),"Loops: "+loop+"   |   ECHO decisions this loop: "+decisions,label);
            if(GUI.Button(new Rect(360,405,560,52),level==3?"FINAL TRANSMISSION   [ENTER]":"NEXT MISSION   [ENTER]",button)) Advance();
            if(GUI.Button(new Rect(360,465,560,34),"EXPORT METRICS",button)) Export();
        }
        void EndGUI()
        {
            Shade(); Panel(new Rect(295,145,690,430));
            GUI.Label(new Rect(330,176,630,68),"TRANSMISSION RECEIVED",header);
            GUI.Label(new Rect(330,258,620,140),"You broke the time anomaly and escaped with ECHO. Every mistake became experience. Every rewind brought you closer to freedom.\n\nECHO: “I remember.”",detail);
            if(GUI.Button(new Rect(330,421,620,50),"SAVE LEARNING REPORT",button)) Export();
            if(GUI.Button(new Rect(330,478,620,50),"RETURN TO TITLE   [ENTER]",button)) mode=ScreenMode.Title;
        }
    }
}
