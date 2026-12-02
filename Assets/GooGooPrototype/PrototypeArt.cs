using System;
using System.Collections.Generic;
using UnityEngine;

namespace GooGoo
{
    internal sealed class PrototypeArt : IDisposable
    {
        internal sealed class BirdModel { internal Transform Root, Visual; }
        internal static readonly Color[] Accent = {Hex(0x50F5A6),Hex(0xFFD36E),Hex(0x74C6FF),Hex(0xFF85BA)};
        internal static readonly Color Mint = Hex(0x69FFC2), Lilac = Hex(0xB7A4FF), Peach = Hex(0xFF9D73);
        private readonly Dictionary<Color,Material> materials = new();
        private readonly Transform world;
        private readonly Shader shader;
        private Transform guard, guardBody, pulse, danceLamp, songLamp, barbecue;
        private Transform[] ties;
        internal Camera Camera { get; }

        internal PrototypeArt(Transform host)
        {
            world = Group("Game world", host);
            shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            var cameraObject = new GameObject("GooGoo overview camera");
            cameraObject.transform.SetParent(world, false);
            Camera = cameraObject.AddComponent<Camera>();
            Camera.orthographic = true;
            Camera.orthographicSize = 10.75f;
            Camera.farClipPlane = 100;
            Camera.clearFlags = CameraClearFlags.SolidColor;
            Camera.backgroundColor = Hex(0x0B1120);
            Camera.transform.position = new Vector3(0, 25, -18);
            Camera.transform.LookAt(new Vector3(0,0,.2f));
            cameraObject.AddComponent<AudioListener>();

            var lightObject = new GameObject("Moonlight");
            lightObject.transform.SetParent(world, false);
            lightObject.transform.rotation = Quaternion.Euler(51,-34,0);
            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = Hex(0xE5EAFF);
            light.intensity = 1.35f;
            light.shadows = LightShadows.Soft;
        }

        internal void BuildHouse(List<Rect> walls)
        {
            var lot = Group("동네 골목과 주택", world);
            Box(lot,"Lot",new(0,-.28f,0),new(23,.36f,19),Hex(0x263343));
            Box(lot,"House plinth",new(0,-.10f,1.0f),new(19.3f,.22f,13.48f),Hex(0x19272F));
            Floor(lot, "거실", 3.05f, -2.35f, 10.5f, 6.15f, Hex(0xA17B64));
            Floor(lot, "주방", -6.3f, 4.6f, 6.15f, 5.85f, Hex(0x5D7771));
            Floor(lot, "뒷방", 3.2f, 3.6f, 12.3f, 7.84f, Hex(0x657D88));
            Floor(lot, "작은방", -5.7f, -2.05f, 7.5f, 6.6f, Hex(0x8C6672));
            Floor(lot, "현관", 0, -4.6f, 3.1f, 2.0f, Hex(0x557585));
            Floor(lot, "수거 구역", 0, -7.55f, 6.4f, 2.15f, Hex(0x1D5E51));
            for (int i=0; i<8; i++)
            {
                Box(lot,"Pavement dash",new(-8.75f+i*2.5f,-.07f,-8.83f),new(1.3f,.04f,.1f),Hex(0x526178));
                Box(lot,"Collection dash",new(-2.84f+i*.80f,.03f,-6.67f),new(.46f,.025f,.08f),Mint);
            }
            var brick = Hex(0x867673);
            Wall(lot,walls,"후면 벽",0,7.54f,19.0f,.24f,brick);
            Wall(lot,walls,"왼쪽 외벽",-9.45f,1.0f,.25f,13.34f,brick);
            Wall(lot,walls,"오른쪽 외벽",9.45f,1.0f,.25f,13.34f,brick);
            Wall(lot,walls,"현관 왼쪽",-5.60f,-5.60f,7.75f,.26f,brick);
            Wall(lot,walls,"현관 오른쪽",5.60f,-5.60f,7.75f,.26f,brick);
            Wall(lot,walls,"주방 칸막이 A",-3.4f,5.85f,.25f,3.1f,Hex(0x53686D));
            Wall(lot,walls,"주방 칸막이 B",-6.9f,2.55f,5.0f,.25f,Hex(0x53686D));
            Wall(lot,walls,"작은방 칸막이",-3.15f,-3.82f,.25f,3f,Hex(0x76565B));
            Wall(lot,walls,"뒷방 칸막이",1.72f,1.75f,4.38f,.26f,Hex(0x576B7C));
            Wall(lot,walls,"오른쪽 칸막이",5.55f,.52f,.23f,2.45f,Hex(0x576B7C));

            Furniture(lot,walls,"거실 소파",2.6f,-1.6f,2.8f,1.0f,.64f,Hex(0x41606F));
            Box(lot,"소파 등받이",new(2.6f,.64f,-1.23f),new(2.8f,.50f,.27f),Hex(0x385766));
            Furniture(lot,walls,"부엌 조리대",-6.45f,7.0f,5.15f,.64f,.97f,Hex(0xC1A187));
            Furniture(lot,walls,"냉장고",-8.88f,5.9f,.72f,.86f,1.45f,Hex(0xB2C8C4));
            Furniture(lot,walls,"작은방 이불장",-8.85f,-.05f,.62f,2.1f,1.08f,Hex(0xAA846B));
            Furniture(lot,walls,"뒷방 수납장",3.36f,5.30f,1.12f,1.05f,.72f,Hex(0xB49276));
            Furniture(lot,walls,"빨래 바구니",6.42f,6.78f,1.07f,.65f,.52f,Hex(0xC6AC7B));
            Floor(lot,"거실 러그",1.9f,-3.1f,4.8f,2.64f,Hex(0xA95958),.025f);
            for (int i=0; i<4; i++)
            {
                Box(lot,"Rug weave",new(-.25f+i*1.42f,.043f,-3.1f),new(.085f,.014f,2.55f),Hex(0xCD8A76));
                Box(lot,"Kitchen tile",new(-8.6f+i*1.35f,.016f,4.95f),new(.04f,.012f,4.5f),Hex(0x739088));
            }
            for (int i = 0; i < 4; i++)
            {
                Box(lot,"Brick facade",new(-8f+i*1.43f,.68f,-5.76f),new(.94f,.18f,.035f),Hex(0xD49377));
                Box(lot,"Brick facade",new(3.8f+i*1.43f,.68f,-5.76f),new(.94f,.18f,.035f),Hex(0xD49377));
            }
            for (int i=-1; i<=1; i+=2)
            {
                Box(lot,"Doorway frame",new(i*1.62f,.66f,-5.64f),new(.15f,1.28f,.27f),Hex(0xEEBD86));
                Box(lot,"House number",new(i*1.94f,1.02f,-5.78f),new(.32f,.27f,.045f),Hex(0xAAD6F0));
                Box(lot,"Planter",new(i*7.95f,.17f,-7.2f),new(1.68f,.38f,.82f),Hex(0x455773));
                for (int j=0;j<4;j++) Ball(lot,"Street shrub",new(i*7.95f-.56f+j*.37f,.55f,-7.2f),new(.52f,.57f,.52f),Hex(j%2==0?0x527C75u:0x437269u));
            }
            danceLamp = Station("춤", GooGooPrototype.DanceFloor, Lilac);
            songLamp = Station("노래", GooGooPrototype.SongFloor, Peach);
            StandAndGrill();
            BuildGuard();
        }

        private void Wall(Transform parent,List<Rect> walls,string name,float x,float z,float w,float d,Color c)
        {
            walls.Add(new Rect(x-w/2,z-d/2,w,d));
            Box(parent,name,new(x,.36f,z),new(w,.74f,d),c);
            Box(parent,"Wall cap",new(x,.747f,z),new(w+.055f,.075f,d+.055f),Hex(0xEEE1C8));
        }

        private void Furniture(Transform parent,List<Rect> walls,string name,float x,float z,float w,float d,float h,Color color)
        {
            walls.Add(new Rect(x-w/2,z-d/2,w,d));
            Box(parent,name,new(x,h*.5f,z),new(w,h,d),color);
        }

        private void Floor(Transform parent,string name,float x,float z,float w,float d,Color color,float y = .008f)
            => Box(parent,name,new(x,y-.021f,z),new(w,.04f,d),color);

        private Transform Station(string name, Vector2 pos, Color color)
        {
            var station = Group(name,world);
            station.position = At(pos,.015f);
            Cylinder(station,"Station mat",new(0,.016f,0),new(2.15f,.035f,2.15f),Hex(0x32344D));
            var bulb = Cylinder(station,"Station light",new(0,.045f,0),new(1.8f,.014f,1.8f),color);
            for (int i=0;i<6;i++)
                Box(station,"Floor stripes",new((i%3-1)*.38f,.065f,((i/3)-.5f)*.53f),new(.24f,.033f,.14f),Hex(0x272A3C));
            return bulb;
        }

        private void StandAndGrill()
        {
            var frame = Group("밧줄 거치대",world);
            frame.position = At(GooGooPrototype.Rope,.02f);
            var timber = Hex(0x6D4B3F);
            foreach (int side in new[]{-1,1})
            {
                Box(frame,"Upright",new(side*1.41f,1.18f,.15f),new(.14f,2.36f,.14f),timber);
                Box(frame,"Foot",new(side*1.41f,.05f,.15f),new(.39f,.10f,.36f),Hex(0x514047));
            }
            Box(frame,"Beam",new(0,2.38f,.15f),new(3.01f,.16f,.18f),timber);
            ties = new Transform[4];
            for (int i=0;i<4;i++)
            {
                var rope = Group("포획 밧줄 " + (i+1), frame);
                rope.localPosition = new Vector3((i-1.5f)*.7f,0,.09f);
                Box(rope,"Hanging rope",new(0,2.02f,0),new(.047f,.60f,.05f),Hex(0xD8B877));
                Cylinder(rope,"Ankle knot",new(0,1.57f,0),new(.24f,.06f,.18f),Hex(0xD8B877));
                ties[i] = rope;
            }
            barbecue = Group("만화 바비큐",frame);
            barbecue.localPosition = new Vector3(0,.08f,0);
            Box(barbecue,"Grill",new(0,.13f,0),new(2.85f,.24f,.98f),Hex(0x272C3A));
            for (int i=0;i<8;i++) Box(barbecue,"Glow",new(-1.2f+i*.35f,.28f,0),new(.18f,.10f,.57f),Hex(i%2==0?0xEE664Du:0xFFAB55u));
            barbecue.gameObject.SetActive(false);
        }

        internal void ShowStations(bool danced,bool sang,bool ended)
        {
            danceLamp.GetComponent<Renderer>().sharedMaterial = Material(danced?Mint:Lilac);
            songLamp.GetComponent<Renderer>().sharedMaterial = Material(sang?Mint:Peach);
            barbecue.gameObject.SetActive(ended);
        }

        internal void ShowTie(int slot,bool tied) => ties[slot].gameObject.SetActive(tied);

        internal BirdModel MakeBird(int index)
        {
            var root = Group("비둘기 " + (index+1),world);
            Cylinder(root,"Player ring",new(0,.025f,0),new(.97f,.023f,.97f),Accent[index]);
            var visual = Group("No flight · hands",root);
            var wing = Hex(index==3?0x5D6D84u:0x566279u);
            Ball(visual,"Plump grey body",new(0,.49f,-.08f),new(.64f,.67f,.79f),Hex(0x98A7B6));
            Ball(visual,"Chest",new(0,.47f,.18f),new(.49f,.53f,.49f),Hex(0xB9C3C9));
            Ball(visual,"Iridescent neck",new(0,.76f,.17f),new(.37f,.33f,.36f),Hex(0x44877F));
            Ball(visual,"Head",new(0,.96f,.24f),new(.43f,.39f,.43f),Hex(0x6E7E94));
            var tail = Box(visual,"Tail feathers",new(0,.33f,-.54f),new(.31f,.14f,.51f),Hex(0x34475C));
            tail.localRotation = Quaternion.Euler(-19,0,0);
            Ball(visual,"Beak",new(0,.92f,.50f),new(.17f,.12f,.22f),Hex(0xE1AC77));
            foreach (int side in new[]{-1,1})
            {
                float s = side;
                Ball(visual,"Eye white",new(s*.17f,.985f,.37f),new(.125f,.13f,.11f),Hex(0xF5F1EB));
                Ball(visual,"Eye",new(s*.199f,.984f,.407f),new(.065f,.074f,.062f),Hex(0x192334));
                Ball(visual,"Short arm",new(s*.30f,.53f,.13f),new(.18f,.30f,.27f),wing);
                Ball(visual,"Working hand",new(s*.36f,.47f,.30f),new(.15f,.17f,.14f),Hex(0xE0BCAC));
                Ball(visual,"Thumb",new(s*.31f,.53f,.343f),new(.069f,.08f,.06f),Hex(0xE0BCAC));
                Box(visual,"Foot",new(s*.15f,.10f,.035f),new(.125f,.15f,.22f),Hex(0xD7825D));
            }
            var band = Box(visual,"Team band",new(0,.73f,.33f),new(.38f,.092f,.081f),Accent[index]);
            band.localRotation = Quaternion.Euler(0,0,10);
            return new BirdModel { Root = root, Visual = visual };
        }

        internal Transform MakeItem(int id,string name)
        {
            var obj = Group(name,world);
            Cylinder(obj,"Item marker",new(0,-.20f,0),new(.86f,.025f,.86f),Hex(0xEFBE78));
            switch (id)
            {
                case 0:
                    Cylinder(obj,"밥솥 본체",new(0,.15f,0),new(.66f,.36f,.62f),Hex(0xDFE5ED));
                    Cylinder(obj,"밥솥 뚜껑",new(0,.35f,0),new(.63f,.11f,.61f),Hex(0xB34C55));
                    Box(obj,"밥솥 손잡이",new(0,.44f,0),new(.28f,.075f,.13f),Hex(0x75374B)); break;
                case 1:
                    Box(obj,"리모컨",new(0,.065f,0),new(.29f,.12f,.56f),Hex(0x18354A));
                    for (int i=0;i<4;i++) Box(obj,"버튼",new(0,.14f,-.17f+.11f*i),new(.095f,.025f,.067f),i==3?Peach:Hex(0xB8DCE5)); break;
                case 2:
                    Cylinder(obj,"기름병",new(0,.20f,0),new(.29f,.44f,.29f),Hex(0xCF8640));
                    Cylinder(obj,"라벨",new(0,.17f,0),new(.30f,.18f,.30f),Hex(0xF0D5A8));
                    Cylinder(obj,"뚜껑",new(0,.46f,0),new(.18f,.10f,.18f),Hex(0xB73C35)); break;
                case 3:
                    Cylinder(obj,"우산 살대",new(0,.25f,0),new(.065f,.56f,.065f),Hex(0xC1CDD8));
                    Ball(obj,"우산 천",new(0,.43f,0),new(.63f,.22f,.63f),Lilac); break;
                case 4:
                    Ball(obj,"수박",new(0,.20f,0),new(.58f,.49f,.55f),Hex(0x79B36C));
                    for(int i=-1;i<=1;i++) Ball(obj,"수박 줄무늬",new(i*.15f,.24f,0),new(.078f,.46f,.53f-Mathf.Abs(i)*.09f),Hex(0x3D815C)); break;
                case 5:
                    Cylinder(obj,"휴지",new(0,.15f,0),new(.49f,.31f,.49f),Hex(0xF5EDEF));
                    Cylinder(obj,"심",new(0,.31f,0),new(.183f,.02f,.183f),Hex(0xA4775E)); break;
                case 6:
                    foreach(int s in new[]{-1,1})
                    { Ball(obj,"슬리퍼 밑창",new(s*.14f,.035f,0),new(.24f,.09f,.54f),Hex(0xD982A2)); Ball(obj,"슬리퍼 윗면",new(s*.14f,.12f,.108f),new(.23f,.19f,.29f),Hex(0xB9577F)); } break;
                case 7:
                    Cylinder(obj,"컵라면",new(0,.15f,0),new(.41f,.33f,.41f),Hex(0xD36349));
                    Cylinder(obj,"뚜껑",new(0,.32f,0),new(.49f,.04f,.49f),Hex(0xF3BC59)); break;
                case 8:
                    for (int i=0;i<3;i++)
                    { var clip=Box(obj,"빨래집게",new(-.15f+i*.15f,.09f,0),new(.12f,.16f,.49f),Accent[i]); clip.localRotation=Quaternion.Euler(0,(i-1)*23,0); } break;
                case 9:
                    Cylinder(obj,"물컵",new(0,.18f,0),new(.38f,.38f,.38f),Hex(0x57B9D7));
                    Cylinder(obj,"물 표면",new(0,.38f,0),new(.29f,.018f,.29f),Hex(0xA3ECF5)); break;
                case 10:
                    Box(obj,"고무장갑",new(0,.08f,0),new(.34f,.12f,.37f),Hex(0xF15F81));
                    for (int i=0;i<4;i++) Ball(obj,"장갑 손가락",new(-.13f+i*.082f,.085f,.23f),new(.071f,.10f,.24f),Hex(0xF15F81)); break;
                default:
                    Box(obj,"빗",new(0,.06f,-.12f),new(.51f,.09f,.19f),Hex(0xC69C65));
                    for (int i=0;i<7;i++) Box(obj,"빗살",new(-.23f+i*.075f,.065f,.03f),new(.042f,.085f,.21f),Hex(0xEEBF81)); break;
            }
            return obj;
        }

        private void BuildGuard()
        {
            guard = Group("동네 관리인", world);
            guardBody = Group("관리인 모델", guard);
            pulse = Cylinder(guard,"Warning circle",new(0,.035f,0),new(1.6f,.024f,1.6f),Hex(0xCB695B));
            foreach(int s in new[]{-1,1})
            {
                Box(guardBody,"바지",new(s*.16f,.36f,0),new(.22f,.65f,.23f),Hex(0x313D54));
                Box(guardBody,"신발",new(s*.16f,.11f,.094f),new(.27f,.19f,.37f),Hex(0x202C3F));
                Ball(guardBody,"작업복 팔",new(s*.40f,.98f,.04f),new(.25f,.46f,.26f),Hex(0xBF7758));
            }
            Box(guardBody,"작업복",new(0,.96f,0),new(.65f,.64f,.44f),Hex(0xB46E57));
            Ball(guardBody,"머리",new(0,1.45f,0),new(.50f,.46f,.45f),Hex(0xC4977A));
            Box(guardBody,"모자",new(0,1.60f,.05f),new(.52f,.16f,.47f),Hex(0x543E5E));
            Box(guardBody,"모자 챙",new(0,1.56f,.30f),new(.45f,.052f,.27f),Hex(0x543E5E));
            Cylinder(guardBody,"랜턴",new(.42f,.81f,.26f),new(.2f,.28f,.20f),Hex(0xF8CE89));
        }

        internal void MoveGuard(Vector2 position,bool chasing)
        {
            guard.position = At(position,0);
            guardBody.localPosition = new Vector3(0,Mathf.Abs(Mathf.Sin(Time.time*(chasing?17:8)))*.065f,0);
            pulse.GetComponent<Renderer>().sharedMaterial = Material(chasing?Hex(0xF56860):Hex(0xEAB778));
            float width = chasing ? 1.36f + Mathf.Sin(Time.time*12f)*.19f : 1.05f;
            pulse.localScale = new Vector3(width,.024f,width);
        }

        internal void FaceGuard(Vector2 d) => guard.rotation = Quaternion.LookRotation(new Vector3(d.x,0,d.y));
        internal static Vector3 At(Vector2 p,float y) => new(p.x,y,p.y);
        internal static Color Hex(uint rgb) => new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255);

        internal static Transform Group(string name,Transform parent)
        {
            var obj = new GameObject(name).transform;
            obj.SetParent(parent,false);
            return obj;
        }

        private Transform Primitive(PrimitiveType kind,Transform parent,string name,Vector3 position,Vector3 scale,Color color)
        {
            var obj = GameObject.CreatePrimitive(kind);
            obj.name = name;
            obj.transform.SetParent(parent,false);
            obj.transform.localPosition = position;
            obj.transform.localScale = scale;
            UnityEngine.Object.Destroy(obj.GetComponent<Collider>());
            obj.GetComponent<Renderer>().sharedMaterial = Material(color);
            return obj.transform;
        }

        private Transform Box(Transform p,string n,Vector3 o,Vector3 s,Color c) => Primitive(PrimitiveType.Cube,p,n,o,s,c);
        private Transform Ball(Transform p,string n,Vector3 o,Vector3 s,Color c) => Primitive(PrimitiveType.Sphere,p,n,o,s,c);
        private Transform Cylinder(Transform p,string n,Vector3 o,Vector3 s,Color c) => Primitive(PrimitiveType.Cylinder,p,n,o,new Vector3(s.x,s.y*.5f,s.z),c);

        private Material Material(Color color)
        {
            if (materials.TryGetValue(color,out var value)) return value;
            var material = new Material(shader) { color=color, name="GooGoo prop" };
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness",.18f);
            materials[color]=material;
            return material;
        }

        public void Dispose() { foreach (var material in materials.Values) UnityEngine.Object.Destroy(material); }
    }
}
