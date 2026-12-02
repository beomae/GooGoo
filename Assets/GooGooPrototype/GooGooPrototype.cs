using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GooGoo
{
    [DisallowMultipleComponent]
    public sealed class GooGooPrototype : MonoBehaviour
    {
        internal enum RoundState { Ready, Memorize, Raid, Escaped, Barbecue }
        internal const float MemorySeconds = 3f;
        internal const int CorrectPoints = 100;
        internal const int WrongPoints = -30;
        internal static readonly Vector2 Exit = new(0f, -7.45f);
        internal static readonly Vector2 Rope = new(7.8f, 4.45f);
        internal static readonly Vector2 DanceFloor = new(-7.2f, 1.65f);
        internal static readonly Vector2 SongFloor = new(6.5f, -1.7f);

        internal sealed class Bird
        {
            internal int Slot;
            internal PrototypeArt.BirdModel Model;
            internal Gamepad Pad;
            internal Vector2 Pos;
            internal int Target, Score;
            internal Item Held;
            internal bool Caught, Delivered, Moving, Running;
            internal float SafeUntil, EmoteUntil;
            internal int Emote;
        }

        internal sealed class Item
        {
            internal int Id, Gate;
            internal string Name;
            internal Vector2 Home;
            internal Transform Visual;
            internal Bird Owner;
            internal bool Delivered;
        }

        private readonly List<Rect> walls = new();
        private readonly List<Item> items = new();
        private readonly Bird[] birds = new Bird[4];
        private static readonly Vector2[] Patrol = {new(-6.8f, 4.3f), new(0f, 5.8f), new(6.6f, 1f), new(-1.5f, -2f)};
        private static readonly Vector2Int[] Directions = {new(1,0), new(-1,0), new(0,1), new(0,-1)};
        private static readonly Vector2Int GridMin = new(-9,-5);
        private static readonly Vector2Int GridMax = new(9,7);
        private const int GridWidth = 19, GridHeight = 13;
        private readonly int[] predecessors = new int[GridWidth * GridHeight];
        private readonly int[] queue = new int[GridWidth * GridHeight];
        private PrototypeArt art;
        private PrototypeHud hud;
        private AudioSource audioSource;
        private AudioClip positive, negative, song, caught;
        private RoundState state;
        private float phaseEnds, nextPath, noticeEnds, nextPads;
        private int keyboardSlot, patrolIndex, nextGuardSound;
        private bool danceDone, songDone;
        private Bird chase;
        private Vector2 guardPos, waypoint;
        private string notice = "";

        internal IReadOnlyList<Bird> Birds => birds;
        internal IReadOnlyList<Item> Items => items;
        internal RoundState State => state;
        internal int KeyboardSlot => keyboardSlot;
        internal int CorrectCount { get { int count = 0; foreach (var bird in birds) if (bird.Delivered) count++; return count; } }
        internal int CaughtCount { get { int count = 0; foreach (var bird in birds) if (bird.Caught) count++; return count; } }
        internal int TeamScore { get { int total = 0; foreach (var bird in birds) total += bird.Score; return total; } }
        internal bool DanceDone => danceDone;
        internal bool SongDone => songDone;
        internal float MemoryLeft => Mathf.Max(0f, phaseEnds - Time.time);
        internal string Notice => Time.time < noticeEnds ? notice : "";
        internal int ChasedSlot => chase == null ? -1 : chase.Slot;

        private void Awake()
        {
            art = new PrototypeArt(transform);
            art.BuildHouse(walls);
            var specs = new (string name, float x, float z, int gate)[] {
                ("밥솥", -6.8f, 5.65f, 1), ("리모컨", 2.2f, -3.65f, 0),
                ("참기름", -8.0f, 3.85f, 1), ("우산", 8.1f, -3.1f, 0),
                ("수박", 6.7f, 1.0f, 2), ("휴지", -2.8f, 5.65f, 0),
                ("슬리퍼", -4.3f, -4.15f, 0), ("컵라면", 4.7f, 5.85f, 0),
                ("빨래집게", 8.2f, 2.8f, 2), ("물컵", -4.7f, 3.25f, 0),
                ("고무장갑", -2.25f, -0.95f, 0), ("빗", -7.4f, -2.35f, 0),
            };
            for (int i = 0; i < specs.Length; i++)
            {
                var s = specs[i];
                var pos = new Vector2(s.x, s.z);
                items.Add(new Item { Id = i, Gate = s.gate, Name = s.name, Home = pos, Visual = art.MakeItem(i, s.name) });
            }
            for (int i = 0; i < birds.Length; i++)
                birds[i] = new Bird { Slot = i, Model = art.MakeBird(i) };
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            positive = Tone("Score up", 523f, 659f, 784f);
            negative = Tone("Score down", 392f, 247f);
            song = Tone("Pigeon song", 392f, 523f, 440f, 587f, 523f);
            caught = Tone("Captured", 220f, 165f);
            hud = new PrototypeHud(this, art.Camera);
            ResetRound();
        }

        private void Update()
        {
            RefreshPads();
            var keys = Keyboard.current;
            if (keys != null)
            {
                if (keys.digit1Key.wasPressedThisFrame) SwitchTo(0);
                if (keys.digit2Key.wasPressedThisFrame) SwitchTo(1);
                if (keys.digit3Key.wasPressedThisFrame) SwitchTo(2);
                if (keys.digit4Key.wasPressedThisFrame) SwitchTo(3);
            }
            bool startPressed = keys != null && (keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame);
            foreach (var pad in Gamepad.all) startPressed |= pad.startButton.wasPressedThisFrame;
            if (state == RoundState.Ready && startPressed) BeginMemory();
            if ((state is RoundState.Escaped or RoundState.Barbecue) &&
                (startPressed || (keys != null && keys.rKey.wasPressedThisFrame))) ResetRound();
            if (state == RoundState.Memorize && Time.time >= phaseEnds) BeginRaid();

            if (state == RoundState.Raid)
            {
                foreach (var bird in birds) TickBird(bird, keys);
                if (state == RoundState.Raid) TickGuard(Time.deltaTime);
            }
            foreach (var bird in birds) { ShowBird(bird); art.ShowTie(bird.Slot, bird.Caught); }
            foreach (var item in items) ShowItem(item);
            art.MoveGuard(guardPos, chase != null);
            art.ShowStations(danceDone, songDone, state == RoundState.Barbecue);
            hud.Refresh();
        }

        private void RefreshPads()
        {
            if (Time.unscaledTime < nextPads) return;
            nextPads = Time.unscaledTime + .4f;
            for (int i = 1; i < birds.Length; i++)
                if (birds[i].Pad != null && !birds[i].Pad.added) birds[i].Pad = null;
            foreach (var pad in Gamepad.all)
            {
                if (Array.Exists(birds, bird => bird.Pad == pad)) continue;
                for (int i = 1; i < birds.Length; i++)
                {
                    if (birds[i].Pad != null) continue;
                    birds[i].Pad = pad;
                    if (keyboardSlot == i) keyboardSlot = 0;
                    break;
                }
            }
        }

        private void SwitchTo(int slot)
        {
            if (birds[slot].Pad == null) keyboardSlot = slot;
        }

        private void ResetRound()
        {
            state = RoundState.Ready;
            keyboardSlot = 0;
            chase = null;
            danceDone = songDone = false;
            guardPos = new Vector2(5.9f, 3.85f);
            waypoint = guardPos;
            patrolIndex = 0;
            nextGuardSound = -1;
            nextPath = 0;
            noticeEnds = 0;
            foreach (var item in items) { item.Owner = null; item.Delivered = false; }
            foreach (var bird in birds)
            {
                bird.Pos = Exit + new Vector2((bird.Slot - 1.5f) * 1.2f, 0f);
                bird.Caught = bird.Moving = bird.Running = bird.Delivered = false;
                bird.Held = null;
                bird.Score = bird.Target = 0;
                bird.SafeUntil = bird.EmoteUntil = 0f;
                bird.Model.Root.rotation = Quaternion.identity;
            }
        }

        private void BeginMemory()
        {
            // Each round has two targets behind the performance challenges and two openly reachable targets.
            var targets = new[] { Pick(new[] {0,2}), Pick(new[] {4,8}), Pick(new[] {1,3,5,6}), Pick(new[] {7,9,10,11}) };
            for (int i = targets.Length - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                (targets[j], targets[i]) = (targets[i], targets[j]);
            }
            for (int i = 0; i < birds.Length; i++) birds[i].Target = targets[i];
            state = RoundState.Memorize;
            phaseEnds = Time.time + MemorySeconds;
        }

        private static int Pick(int[] values) => values[UnityEngine.Random.Range(0, values.Length)];

        private void BeginRaid()
        {
            state = RoundState.Raid;
            Tell("기억 끝! 현관을 통해 들어가세요.", 2.2f);
        }

        private void TickBird(Bird bird, Keyboard keys)
        {
            if (bird.Caught) return;
            var pad = bird.Pad;
            var direction = pad == null ? Vector2.zero : pad.leftStick.ReadValue();
            bool sprint = pad != null && (pad.rightTrigger.isPressed || pad.leftStickButton.isPressed);
            bool interact = pad != null && pad.buttonSouth.wasPressedThisFrame;
            bool dance = pad != null && pad.buttonWest.wasPressedThisFrame;
            bool sing = pad != null && pad.buttonNorth.wasPressedThisFrame;
            if (bird.Slot == keyboardSlot && keys != null)
            {
                direction += new Vector2(Axis(keys.dKey.isPressed || keys.rightArrowKey.isPressed, keys.aKey.isPressed || keys.leftArrowKey.isPressed),
                    Axis(keys.wKey.isPressed || keys.upArrowKey.isPressed, keys.sKey.isPressed || keys.downArrowKey.isPressed));
                sprint |= keys.leftShiftKey.isPressed || keys.rightShiftKey.isPressed;
                interact |= keys.eKey.wasPressedThisFrame;
                dance |= keys.fKey.wasPressedThisFrame;
                sing |= keys.gKey.wasPressedThisFrame;
            }
            if (dance) Perform(bird, 1);
            if (sing) Perform(bird, 2);
            var move = Vector2.ClampMagnitude(direction, 1f);
            bird.Moving = move.sqrMagnitude > .04f && Time.time >= bird.EmoteUntil;
            bird.Running = bird.Moving && sprint;
            if (bird.Moving)
            {
                float speed = sprint ? 5.5f : 3.5f;
                if (bird.Held != null) speed *= .91f;
                bird.Pos = Slide(bird.Pos, move * (speed * Time.deltaTime), .25f, false);
                bird.Model.Root.rotation = Quaternion.LookRotation(new Vector3(move.x, 0, move.y));
            }
            if (interact) Interact(bird);
        }

        private static float Axis(bool positive, bool negative) => (positive ? 1f : 0f) - (negative ? 1f : 0f);

        private void Perform(Bird bird, int type)
        {
            var marker = type == 1 ? DanceFloor : SongFloor;
            if ((bird.Pos - marker).sqrMagnitude > 2.25f || Time.time < bird.EmoteUntil) return;
            bird.EmoteUntil = Time.time + .9f;
            bird.Emote = type;
            if (type == 1) danceDone = true; else songDone = true;
            Play(type == 1 ? positive : song);
            Tell(type == 1 ? "춤 성공! 밥솥·참기름을 가져갈 수 있어요." : "노래 성공! 수박·빨래집게를 가져갈 수 있어요.", 2f);
        }

        internal bool Locked(Item item) => item.Gate == 1 && !danceDone || item.Gate == 2 && !songDone;

        private Item NearbyItem(Bird bird)
        {
            Item best = null;
            float limit = 1.35f * 1.35f;
            foreach (var item in items)
            {
                if (item.Owner != null || item.Delivered) continue;
                float range = (item.Home - bird.Pos).sqrMagnitude;
                if (range > limit || !ClearLine(bird.Pos, item.Home, .02f)) continue;
                best = item;
                limit = range;
            }
            return best;
        }

        private bool AtExit(Bird bird) => bird.Pos.y <= -6.7f && Mathf.Abs(bird.Pos.x) < 3.25f;
        private bool AtRope(Bird bird) => (bird.Pos - Rope).sqrMagnitude <= 2.4f && ClearLine(bird.Pos, Rope, .02f);

        internal string ActionHint(Bird bird)
        {
            if (bird.Caught) return "포획됨 · 다른 비둘기가 밧줄에서 구출";
            string action = bird.Pad != null ? "A" : "E";
            if (AtRope(bird) && CaughtCount > 0) return $"{action}  밧줄 풀기";
            if (bird.Held != null)
                return AtExit(bird) ? $"{action}  {bird.Held.Name} 제출" : $"현관 밖 수거 구역에 제출";
            var item = NearbyItem(bird);
            if (item != null) return Locked(item) ? $"{item.Name} · 먼저 {(item.Gate == 1 ? "춤" : "노래")}" : $"{action}  {item.Name} 줍기";
            if ((bird.Pos - DanceFloor).sqrMagnitude < 2.25f) return (bird.Pad != null ? "X" : "F") + "  춤추기";
            if ((bird.Pos - SongFloor).sqrMagnitude < 2.25f) return (bird.Pad != null ? "Y" : "G") + "  노래하기";
            return bird.Delivered ? "배달 완료 · 나머지 비둘기를 도와주세요" : "내 물건을 찾아 현관 밖까지 운반";
        }

        private void Interact(Bird bird)
        {
            if (AtRope(bird) && CaughtCount > 0)
            {
                foreach (var friend in birds)
                {
                    if (!friend.Caught) continue;
                    friend.Caught = false;
                    friend.Pos = Rope + new Vector2(-.45f, -1.35f);
                    friend.SafeUntil = Time.time + 2.8f;
                    friend.Model.Root.rotation = Quaternion.identity;
                    Tell($"비둘기 {friend.Slot + 1} 구출!", 1.6f);
                    Play(positive);
                    return;
                }
            }
            if (bird.Held != null)
            {
                if (AtExit(bird)) Deliver(bird);
                else Tell("현관 밖 초록색 수거 구역에서 제출하세요.", 1.35f);
                return;
            }
            var item = NearbyItem(bird);
            if (item == null || bird.Delivered) return;
            if (Locked(item)) { Tell("물건을 열려면 먼저 공연을 끝내세요.", 1.5f); return; }
            item.Owner = bird;
            bird.Held = item;
            Tell($"비둘기 {bird.Slot + 1} · {item.Name} 운반 중", 1.25f);
        }

        private void Deliver(Bird bird)
        {
            var item = bird.Held;
            if (item == null) return;
            bool correct = item.Id == bird.Target;
            bird.Score += correct ? CorrectPoints : WrongPoints;
            bird.Delivered = correct;
            item.Delivered = correct;
            bird.Held = null;
            item.Owner = null;
            Play(correct ? positive : negative);
            Tell(correct ? $"정답! 비둘기 {bird.Slot + 1}   +{CorrectPoints}" : $"다른 물건! 비둘기 {bird.Slot + 1}   {WrongPoints}", 1.9f);
            if (CorrectCount == 4) { chase = null; state = RoundState.Escaped; }
        }

        private void Capture(Bird bird)
        {
            if (bird.Held != null) { bird.Held.Owner = null; bird.Held = null; }
            bird.Caught = true;
            bird.Moving = bird.Running = false;
            bird.EmoteUntil = 0;
            chase = null;
            nextPath = 0;
            nextGuardSound = -1;
            Play(caught);
            Tell($"비둘기 {bird.Slot + 1} 포획! 밧줄에서 구할 수 있어요.", 2f);
            if (CaughtCount == 4) { state = RoundState.Barbecue; return; }
            if (bird.Slot != keyboardSlot) return;
            for (int k = 1; k <= 4; k++)
            {
                int slot = (keyboardSlot + k) % 4;
                if (!birds[slot].Caught && birds[slot].Pad == null) { keyboardSlot = slot; break; }
            }
        }

        private void TickGuard(float dt)
        {
            if (chase != null && (chase.Caught || chase.Pos.y < -5.92f || Time.time < chase.SafeUntil ||
                (chase.Pos - guardPos).sqrMagnitude > 9.5f * 9.5f)) chase = null;
            Bird visible = null;
            float best = float.PositiveInfinity;
            foreach (var bird in birds)
            {
                if (bird.Caught || bird.Pos.y < -5.92f || Time.time < bird.SafeUntil) continue;
                float range = (bird.Pos - guardPos).sqrMagnitude;
                float detection = bird.Running ? 5.8f : 4.0f;
                if (Time.time < bird.EmoteUntil) detection = 8.4f;
                if (range >= best || range > detection * detection ||
                    (!ClearLine(guardPos,bird.Pos,.05f) && Time.time >= bird.EmoteUntil)) continue;
                visible = bird;
                best = range;
            }
            if (visible != null && visible != chase) { chase = visible; nextPath = 0; }
            if (chase != null && nextGuardSound != chase.Slot)
            {
                nextGuardSound = chase.Slot;
                Tell($"관리인이 비둘기 {chase.Slot + 1}을 발견했어요!", 1.4f);
            }
            if (chase == null) nextGuardSound = -1;
            Vector2 goal = chase == null ? Patrol[patrolIndex] : chase.Pos;
            if (chase == null && (goal - guardPos).sqrMagnitude < .62f)
            {
                patrolIndex = (patrolIndex + 1) % Patrol.Length;
                goal = Patrol[patrolIndex];
                nextPath = 0;
            }
            if (Time.time >= nextPath || (waypoint - guardPos).sqrMagnitude < .10f)
            {
                nextPath = Time.time + .20f;
                waypoint = FindWaypoint(guardPos, goal);
            }
            Vector2 step = Vector2.MoveTowards(guardPos, waypoint, (chase == null ? 1.85f : 4.05f) * dt) - guardPos;
            if (step.sqrMagnitude > .00001f) art.FaceGuard(step);
            guardPos = Slide(guardPos, step, .31f, true);
            if (chase != null && (chase.Pos - guardPos).sqrMagnitude <= .70f * .70f &&
                ClearLine(guardPos, chase.Pos, .06f)) Capture(chase);
        }

        private Vector2 FindWaypoint(Vector2 from, Vector2 goal)
        {
            if (ClearLine(from, goal, .33f)) return goal;
            int start = GridIndex(from), end = GridIndex(goal);
            if (start < 0 || end < 0) return from;
            Array.Fill(predecessors, -1);
            int read = 0, write = 0;
            queue[write++] = start;
            predecessors[start] = start;
            while (read < write && predecessors[end] < 0)
            {
                int cell = queue[read++];
                var point = GridPoint(cell);
                foreach (var direction in Directions)
                {
                    var adjacent = Vector2Int.RoundToInt(point) + direction;
                    if (adjacent.x < GridMin.x || adjacent.x > GridMax.x || adjacent.y < GridMin.y || adjacent.y > GridMax.y) continue;
                    int neighbor = EncodeGrid(adjacent.x,adjacent.y);
                    if (predecessors[neighbor] >= 0 || Blocked(adjacent,.34f,true) || !ClearLine(point,adjacent,.32f)) continue;
                    predecessors[neighbor] = cell;
                    queue[write++] = neighbor;
                }
            }
            if (predecessors[end] < 0) return GridPoint(start);
            int path = end;
            while (predecessors[path] != start && predecessors[path] != path) path = predecessors[path];
            var first = GridPoint(path);
            return ClearLine(from, first, .30f) ? first : GridPoint(start);
        }

        private int GridIndex(Vector2 p)
        {
            int x0 = Mathf.Clamp(Mathf.RoundToInt(p.x), GridMin.x, GridMax.x);
            int y0 = Mathf.Clamp(Mathf.RoundToInt(p.y), GridMin.y, GridMax.y);
            if (p.x < GridMin.x - .6f || p.x > GridMax.x + .6f || p.y < GridMin.y - .6f || p.y > GridMax.y + .6f)
                return -1;
            int best = -1;
            float closest = float.PositiveInfinity;
            for (int y = Mathf.Max(GridMin.y, y0 - 1); y <= Mathf.Min(GridMax.y, y0 + 1); y++)
            for (int x = Mathf.Max(GridMin.x, x0 - 1); x <= Mathf.Min(GridMax.x, x0 + 1); x++)
            {
                var point = new Vector2(x,y);
                float d = (point-p).sqrMagnitude;
                if (d >= closest || Blocked(point,.34f,true) || !ClearLine(p,point,.32f)) continue;
                best = EncodeGrid(x,y);
                closest = d;
            }
            return best;
        }

        private static int EncodeGrid(int x,int y) => (y-GridMin.y)*GridWidth + (x-GridMin.x);
        private static Vector2 GridPoint(int cell) => new(GridMin.x + cell % GridWidth, GridMin.y + cell / GridWidth);

        private bool ClearLine(Vector2 a, Vector2 b, float radius)
        {
            int count = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a,b) / .16f));
            for (int i = 1; i <= count; i++) if (Blocked(Vector2.Lerp(a,b,i/(float)count), radius, false)) return false;
            return true;
        }

        private Vector2 Slide(Vector2 pos, Vector2 movement, float radius, bool guard)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt(movement.magnitude / .16f));
            Vector2 delta = movement / steps;
            for (int i = 0; i < steps; i++)
            {
                var x = pos + new Vector2(delta.x, 0);
                if (!Blocked(x, radius, guard)) pos = x;
                var y = pos + new Vector2(0, delta.y);
                if (!Blocked(y, radius, guard)) pos = y;
            }
            return pos;
        }

        private bool Blocked(Vector2 pos, float r, bool guard)
        {
            if (pos.x < -9.55f + r || pos.x > 9.55f - r || pos.y < (guard ? -5.77f : -8.75f) + r || pos.y > 7.65f - r) return true;
            foreach (var wall in walls)
                if (pos.x > wall.xMin - r && pos.x < wall.xMax + r && pos.y > wall.yMin - r && pos.y < wall.yMax + r) return true;
            return false;
        }

        private void ShowBird(Bird bird)
        {
            float t = Time.time;
            if (bird.Caught)
            {
                var p = Rope + new Vector2((bird.Slot - 1.5f) * .7f, .09f);
                bird.Model.Root.SetPositionAndRotation(PrototypeArt.At(p, 1.66f + Mathf.Sin(t*2.6f + bird.Slot)*.045f), Quaternion.Euler(0,180,180));
                bird.Model.Visual.localPosition = Vector3.zero;
                bird.Model.Visual.localRotation = Quaternion.identity;
                return;
            }
            bird.Model.Root.position = PrototypeArt.At(bird.Pos, .035f);
            bool emoting = t < bird.EmoteUntil;
            bird.Model.Visual.localPosition = new Vector3(0, bird.Moving ? Mathf.Abs(Mathf.Sin(t * 17f)) * .11f : (emoting ? Mathf.Abs(Mathf.Sin(t * 13f)) * .23f : 0), 0);
            bird.Model.Visual.localRotation = Quaternion.Euler(bird.Running ? 10 : 0, emoting && bird.Emote == 1 ? t * 360f : 0, emoting ? Mathf.Sin(t * 13f) * 15f : 0);
        }

        private void ShowItem(Item item)
        {
            item.Visual.gameObject.SetActive(!item.Delivered);
            if (item.Delivered) return;
            if (item.Owner == null)
            {
                float bob = Mathf.Sin(Time.time * 2.6f + item.Id) * .055f;
                item.Visual.SetPositionAndRotation(PrototypeArt.At(item.Home, .27f + bob), Quaternion.Euler(0f, 25f, 0f));
            }
            else
            {
                var root = item.Owner.Model.Root;
                item.Visual.SetPositionAndRotation(root.TransformPoint(new Vector3(0,.42f,.61f)), root.rotation);
            }
        }

        private void Tell(string message, float duration) { notice = message; noticeEnds = Time.time + duration; }
        private void Play(AudioClip clip) => audioSource.PlayOneShot(clip, .42f);

        private static AudioClip Tone(string name, params float[] notes)
        {
            const int rate = 22050, size = 1900;
            var pcm = new float[size * notes.Length];
            for (int i = 0; i < notes.Length; i++)
            for (int j = 0; j < size; j++)
            {
                float env = Mathf.Min(1, j / 100f) * (1 - j / (float)size);
                pcm[i * size + j] = Mathf.Sin(j * notes[i] * 2f * Mathf.PI / rate) * env * .52f;
            }
            var clip = AudioClip.Create(name, pcm.Length, 1, rate, false);
            clip.SetData(pcm, 0);
            return clip;
        }

        private void OnDestroy()
        {
            if (art != null) art.Dispose();
            Destroy(positive);
            Destroy(negative);
            Destroy(song);
            Destroy(caught);
        }
    }
}
