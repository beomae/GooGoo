using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace GooGoo.Editor
{
    [InitializeOnLoad]
    public static class LiveCheck
    {
        private const string Pending = "GooGoo.Verify.Pending";
        private const string Result = "GooGoo.Verify.Result";
        private const BindingFlags All = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static double deadline;

        static LiveCheck() => EditorApplication.playModeStateChanged += Changed;

        public static void Run()
        {
            PrototypeScene.Open();
            SessionState.SetBool(Pending, true);
            SessionState.SetInt(Result, 1);
            EditorApplication.isPlaying = true;
        }

        private static void Changed(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(Pending, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                deadline = EditorApplication.timeSinceStartup + 20;
                EditorApplication.update += Timeout;
                var game = UnityEngine.Object.FindAnyObjectByType<GooGooPrototype>();
                if (!game) { Finish(new Exception("Prototype runtime not found")); return; }
                game.StartCoroutine(Guard(Exercise(game)));
            }
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                SessionState.SetBool(Pending, false);
                EditorApplication.Exit(SessionState.GetInt(Result, 1));
            }
        }

        private static IEnumerator Guard(IEnumerator checks)
        {
            while (true)
            {
                object next;
                try
                {
                    if (!checks.MoveNext()) { Finish(null); yield break; }
                    next = checks.Current;
                }
                catch (Exception error) { Finish(error); yield break; }
                yield return next;
            }
        }

        private static void Timeout()
        {
            if (EditorApplication.timeSinceStartup >= deadline) Finish(new Exception("Play mode smoke timed out"));
        }

        private static void Finish(Exception error)
        {
            EditorApplication.update -= Timeout;
            if (error != null) Debug.LogException(error);
            else Debug.Log("GOOGOO_PLAYMODE_PASS | memory, input, reachability, stations, scoring, capture, rescue, both endings");
            SessionState.SetInt(Result, error == null ? 0 : 1);
            EditorApplication.isPlaying = false;
        }

        private static IEnumerator Exercise(GooGooPrototype game)
        {
            yield return null;
            Check(State(game) == "Ready", "Open ready screen");
            var pad = InputSystem.AddDevice<Gamepad>();
            var keys = InputSystem.AddDevice<Keyboard>();
            keys.MakeCurrent();
            InputSystem.QueueStateEvent(keys, new KeyboardState(Key.Enter));
            for (int n=0;n<12 && State(game)=="Ready";n++) yield return null;
            Check(State(game) == "Memorize", "Enter reveals targets");
            InputSystem.QueueStateEvent(keys, new KeyboardState());
            var birds = (IList)Get(game,"Birds");
            var items = (IList)Get(game,"Items");
            var distinct = new HashSet<int>();
            foreach (var bird in birds) distinct.Add((int)Get(bird,"Target"));
            Check(distinct.Count == 4, "Four different targets");
            var hud = Get(game,"hud");
            var cards = (UnityEngine.UI.Text[])Get(hud,"cardStatus");
            for (int i=0;i<4;i++) Check(cards[i].text == (string)Get(items[(int)Get(birds[i],"Target")],"Name"), "Target visible");
            float memoryStarted = Time.time;
            while (State(game)=="Memorize" && Time.time-memoryStarted<3.3f) yield return null;
            Check(State(game) == "Raid" && Time.time-memoryStarted > 2.8f,"Memory lasts approximately three seconds");
            foreach (var card in cards) Check(!distinct.Contains(-1) && card.text.Contains("숨겨"), "Targets hidden");
            Check(ReferenceEquals(Get(birds[1],"Pad"),pad), "Gamepad assigned to second slot");
            InputSystem.QueueStateEvent(keys,new KeyboardState(Key.W));
            var start = (Vector2)Get(birds[0],"Pos");
            yield return new WaitForSeconds(.24f);
            Check(((Vector2)Get(birds[0],"Pos")).y > start.y + .4f,"Keyboard moves bird");
            InputSystem.QueueStateEvent(keys,new KeyboardState());
            yield return null;

            CheckReachable(game,items);
            var first = birds[0];
            Stand(first,(Vector2)Get(items[0],"Home"));
            Call(game,"Interact",first);
            Check(Get(first,"Held")==null,"Dance item starts locked");
            Stand(first,new Vector2(-7.2f,1.65f));
            Call(game,"Perform",first,1);
            Stand(first,new Vector2(6.5f,-1.7f));
            Set(first,"EmoteUntil",0f);
            Call(game,"Perform",first,2);
            Check((bool)Get(game,"DanceDone") && (bool)Get(game,"SongDone"),"Dance and song unlock their items");

            int target=(int)Get(first,"Target");
            int decoy=target==1?3:1;
            Stand(first,(Vector2)Get(items[decoy],"Home"));
            Call(game,"Interact",first);
            Check(ReferenceEquals(Get(first,"Held"),items[decoy]),"Pick-up takes object into inventory");
            Stand(first,new Vector2(0,-7.45f));
            Call(game,"Interact",first);
            Check((int)Get(first,"Score")==-30 && Get(items[decoy],"Owner")==null && !(bool)Get(items[decoy],"Delivered"),"Wrong object penalizes and returns");

            Stand(first,new Vector2(7.9f,4.2f));
            Set(game,"guardPos",new Vector2(7.9f,4.65f));
            Call(game,"TickGuard",.02f);
            Check((bool)Get(first,"Caught"),"Guard catches a nearby pigeon");
            Stand(birds[1],new Vector2(7.8f,4.45f));
            Call(game,"Interact",birds[1]);
            Check(!(bool)Get(first,"Caught"),"A teammate can rescue the prisoner");

            foreach (var bird in birds)
            {
                var right = items[(int)Get(bird,"Target")];
                Stand(bird,(Vector2)Get(right,"Home"));
                Call(game,"Interact",bird);
                Check(ReferenceEquals(Get(bird,"Held"),right),"Can pick up own target");
                Stand(bird,new Vector2(0,-7.45f));
                Call(game,"Interact",bird);
            }
            Check(State(game)=="Escaped" && (int)Get(game,"TeamScore")==370,"Four correct returns win and score points");
            Call(game,"ResetRound");
            Call(game,"BeginMemory");
            Call(game,"BeginRaid");
            foreach (var bird in birds) Call(game,"Capture",bird);
            yield return null;
            Check(State(game)=="Barbecue" && (int)Get(game,"CaughtCount")==4,"All four caught triggers barbecue");
            var art=Get(game,"art");
            Check(((Transform)Get(art,"barbecue")).gameObject.activeSelf,"Barbecue prop revealed");
            foreach(var bird in birds)
            {
                var model = Get(bird,"Model");
                Check(Vector3.Dot(((Transform)Get(model,"Root")).up,Vector3.up)<-.95f,"Captured bird hangs upside down");
            }
        }

        private static void CheckReachable(GooGooPrototype game,IList items)
        {
            var reachable=new HashSet<Vector2Int>();
            var pending=new Queue<Vector2Int>();
            var start = new Vector2Int(0,-30);
            pending.Enqueue(start); reachable.Add(start);
            var offsets=new[]{Vector2Int.up,Vector2Int.right,Vector2Int.down,Vector2Int.left};
            // The character collision routine is exercised, not a second copy of the wall layout.
            while(pending.Count>0)
            {
                var cell=pending.Dequeue();
                foreach(var offset in offsets)
                {
                    var next=cell+offset;
                    if (reachable.Contains(next) || (bool)Call(game,"Blocked", (Vector2)next*.25f,.25f,false)) continue;
                    reachable.Add(next); pending.Enqueue(next);
                }
            }
            var locations=new List<Vector2>{new(-7.2f,1.65f),new(6.5f,-1.7f),new(7.8f,4.45f)};
            foreach(var item in items) locations.Add((Vector2)Get(item,"Home"));
            foreach(var point in locations)
            {
                bool reached=false;
                foreach(var cell in reachable)
                    if (((Vector2)cell*.25f-point).sqrMagnitude<.45f && (bool)Call(game,"ClearLine",(Vector2)cell*.25f,point,.02f)) { reached=true; break; }
                Check(reached,$"Object or station accessible from entrance at {point}");
            }
        }

        private static void Stand(object bird,Vector2 point) => Set(bird,"Pos",point);
        private static string State(object game) => Get(game,"State").ToString();
        private static void Check(bool condition,string message) { if(!condition) throw new Exception(message); else Debug.Log("GooGoo check: "+message); }
        private static object Get(object obj,string name)
        {
            var t=obj.GetType();
            var prop=t.GetProperty(name,All);
            return prop==null ? t.GetField(name,All).GetValue(obj) : prop.GetValue(obj);
        }
        private static void Set(object obj,string name,object value) => obj.GetType().GetField(name,All).SetValue(obj,value);
        private static object Call(object obj,string name,params object[] arguments) => obj.GetType().GetMethod(name,All).Invoke(obj,arguments);
    }
}
