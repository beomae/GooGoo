using UnityEngine;
using UnityEngine.UI;

namespace GooGoo
{
    internal sealed class PrototypeHud
    {
        private static readonly Color Night = PrototypeArt.Hex(0x101A29);
        private static readonly Color Card = PrototypeArt.Hex(0x1F2C3D);
        private static readonly Color Ink = PrototypeArt.Hex(0xEAF4F9);
        private static readonly Color Muted = PrototypeArt.Hex(0xAEC5D3);
        private static readonly Color Danger = PrototypeArt.Hex(0xFF9C90);
        private readonly GooGooPrototype game;
        private readonly Camera camera;
        private readonly Canvas canvas;
        private readonly RectTransform root;
        private readonly Font font;
        private readonly Text totals, phase, current, hint, toast, overlayTag, overlayTitle, overlayBody, overlayAction;
        private readonly RectTransform overlay, toastPanel;
        private readonly Text[] cardMode = new Text[4], cardScore = new Text[4], cardStatus = new Text[4];
        private readonly Image[] cardBars = new Image[4];
        private readonly Image[] cardBoxes = new Image[4];
        private readonly RectTransform[] itemLabels, playerLabels;
        private readonly Text[] itemNames, playerNames;
        private readonly RectTransform exitMarker, ropeMarker, danceMarker, songMarker;
        private readonly Text danceLabel, songLabel;
        private readonly RectTransform memoryBar;

        internal PrototypeHud(GooGooPrototype game, Camera camera)
        {
            this.game = game;
            this.camera = camera;
            font = Font.CreateDynamicFontFromOSFont(new[] {"Malgun Gothic", "맑은 고딕", "Noto Sans CJK KR", "Arial"}, 24);
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var gui = new GameObject("GooGoo HUD",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
            gui.transform.SetParent(game.transform,false);
            canvas = gui.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = gui.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600,900);
            scaler.matchWidthOrHeight = .55f;
            root = (RectTransform)gui.transform;

            itemLabels = new RectTransform[game.Items.Count];
            itemNames = new Text[game.Items.Count];
            for (int i=0;i<itemLabels.Length;i++)
            {
                itemLabels[i] = Marker("물건 이름", new Vector2(114,25), out itemNames[i],18);
                itemNames[i].text = game.Items[i].Name;
            }
            playerLabels = new RectTransform[4];
            playerNames = new Text[4];
            for (int i=0;i<4;i++)
            {
                playerLabels[i] = Marker("비둘기 번호",new Vector2(40,25),out playerNames[i],18);
                playerNames[i].color = PrototypeArt.Accent[i];
                playerNames[i].text = (i+1).ToString();
            }
            exitMarker = Marker("수거 안내",new Vector2(155,28),out var exitLabel,18);
            exitLabel.text = "현관 밖 · 수거 구역";
            exitLabel.color = PrototypeArt.Mint;
            ropeMarker = Marker("밧줄 안내",new Vector2(131,28),out var ropeLabel,18);
            ropeLabel.text = "포획 밧줄";
            ropeLabel.color = Danger;
            danceMarker = Marker("춤 안내",new Vector2(121,28),out danceLabel,18);
            songMarker = Marker("노래 안내",new Vector2(131,28),out songLabel,18);

            var top = Panel("상단 안내",root,new(0,1),new(1,1),new(28,-71),new(-28,-20),SetAlpha(Night,.96f));
            Label("GOOGOO",top,new(0,0),new(0,1),new(17,0),new(181,0),26,Ink,TextAnchor.MiddleLeft,true);
            Label("골목 비둘기단",top,new(0,0),new(0,1),new(178,0),new(354,0),20,PrototypeArt.Mint,TextAnchor.MiddleLeft,true);
            phase = Label("",top,new(.35f,0),new(.67f,1),Vector2.zero,Vector2.zero,21,Ink,TextAnchor.MiddleCenter,true);
            totals = Label("",top,new(.68f,0),new(1,1),Vector2.zero,new(-18,0),20,Ink,TextAnchor.MiddleRight,true);
            for (int i=0;i<4;i++)
            {
                float left=i*.25f, right=(i+1)*.25f;
                var card = Panel("비둘기 카드 " + (i+1),root,new(left,1),new(right,1),new(i==0?28:5,-142),new(i==3?-28:-5,-79),SetAlpha(Card,.97f));
                cardBoxes[i] = card.GetComponent<Image>();
                cardBars[i] = Panel("비둘기 색",card,new(0,0),new(0,1),Vector2.zero,new(4,0),PrototypeArt.Accent[i]).GetComponent<Image>();
                cardMode[i] = Label("",card,new(0,0),new(1,1),new(15,31),new(-11,-3),18,PrototypeArt.Accent[i],TextAnchor.MiddleLeft,true);
                cardStatus[i] = Label("",card,new(0,0),new(1,0),new(15,4),new(-50,32),19,Ink,TextAnchor.MiddleLeft,true);
                cardScore[i] = Label("",card,new(.64f,0),new(1,1),new(0,0),new(-13,-3),19,Muted,TextAnchor.MiddleRight,true);
            }
            var foot = Panel("조작 안내",root,new(0,0),new(1,0),new(28,18),new(-28,92),SetAlpha(Night,.96f));
            current = Label("",foot,new(0,.42f),new(.25f,1),new(17,0),Vector2.zero,18,PrototypeArt.Mint,TextAnchor.MiddleLeft,true);
            hint = Label("",foot,new(.25f,.42f),new(1,1),Vector2.zero,new(-17,0),21,Ink,TextAnchor.MiddleRight,true);
            Label("키보드   WASD 이동   Shift 달리기   E 줍기·제출·구출   F 춤   G 노래   1–4 교대     |     패드   왼쪽 스틱   RT   A   X   Y",foot,
                new(0,0),new(1,.44f),new(17,0),new(-17,0),16,Muted,TextAnchor.MiddleLeft,false);
            toastPanel=Panel("현재 알림",root,new(.30f,0),new(.70f,0),new(0,108),new(0,148),SetAlpha(Night,.96f));
            toast=Label("",toastPanel,Vector2.zero,Vector2.one,new(8,0),new(-8,0),20,Ink,TextAnchor.MiddleCenter,true);

            overlay=Panel("라운드 안내",root,new(.5f,.5f),new(.5f,.5f),new(-324,-135),new(324,155),SetAlpha(Night,.98f));
            Panel("Top rule",overlay,new(0,1),new(1,1),Vector2.zero+new Vector2(0,-4),Vector2.zero,PrototypeArt.Mint);
            overlayTag=Label("",overlay,new(0,1),new(1,1),new(15,-55),new(-15,-17),18,PrototypeArt.Mint,TextAnchor.MiddleCenter,true);
            overlayTitle=Label("",overlay,new(0,1),new(1,1),new(15,-117),new(-15,-57),48,Ink,TextAnchor.MiddleCenter,true);
            overlayBody=Label("",overlay,new(0,1),new(1,1),new(38,-204),new(-38,-123),20,Muted,TextAnchor.MiddleCenter,false);
            overlayAction=Label("",overlay,new(0,0),new(1,0),new(14,24),new(-14,70),22,PrototypeArt.Mint,TextAnchor.MiddleCenter,true);
            memoryBar = Panel("암기 타이머",root,new(.22f,1),new(.78f,1),new(0,-150),new(0,-145),PrototypeArt.Mint);
        }

        internal void Refresh()
        {
            var state = game.State;
            camera.orthographicSize = Mathf.Max(10.75f, 12.0f / Mathf.Max(.3f,camera.aspect));
            bool memory = state == GooGooPrototype.RoundState.Memorize;
            bool raid = state == GooGooPrototype.RoundState.Raid;
            phase.text = state switch {
                GooGooPrototype.RoundState.Memorize => $"목표 기억   {game.MemoryLeft:0.0}초",
                GooGooPrototype.RoundState.Raid => game.ChasedSlot == -1 ? "물건을 찾고 탈출하세요" : $"비둘기 {game.ChasedSlot+1} 추격 중!",
                GooGooPrototype.RoundState.Barbecue => "전원 포획",
                GooGooPrototype.RoundState.Escaped => "작전 성공",
                _ => "오늘 밤의 작전"};
            phase.color = game.ChasedSlot == -1 ? Ink : Danger;
            totals.text = $"반출 {game.CorrectCount}/4   ·   포획 {game.CaughtCount}/4   ·   {Signed(game.TeamScore)}점";
            for (int i=0;i<4;i++)
            {
                var bird=game.Birds[i];
                bool active=i==game.KeyboardSlot;
                cardMode[i].text = $"비둘기 {i+1}   {(bird.Pad!=null?"패드":active?"키보드":"대기")}";
                cardStatus[i].text = memory ? game.Items[bird.Target].Name : bird.Caught ? "밧줄에 묶임" : bird.Delivered ? "반출 완료" :
                    bird.Held!=null ? $"운반 · {bird.Held.Name}" : state==GooGooPrototype.RoundState.Ready ? "작전 대기" : "목표가 숨겨졌어요";
                cardScore[i].text = Signed(bird.Score);
                cardStatus[i].color = bird.Caught?Danger:memory?PrototypeArt.Accent[i]:Ink;
                cardBars[i].color = bird.Caught?Danger:PrototypeArt.Accent[i];
                cardBoxes[i].color = active||memory ? SetAlpha(Card,.98f) : SetAlpha(Night,.92f);
                playerLabels[i].gameObject.SetActive(raid);
                playerNames[i].text = bird.Caught ? $"×{i+1}" : (i+1).ToString();
                WorldMarker(playerLabels[i],bird.Model.Root.position+new Vector3(0,bird.Caught?.30f:1.18f,0));
            }
            for(int i=0;i<itemLabels.Length;i++)
            {
                var item=game.Items[i];
                bool show=raid && !item.Delivered && item.Owner==null;
                itemLabels[i].gameObject.SetActive(show);
                if (!show) continue;
                itemNames[i].text = game.Locked(item)?$"{item.Name} · {(item.Gate==1?"춤":"노래")}":item.Name;
                itemNames[i].color = game.Locked(item)?Muted:Ink;
                WorldMarker(itemLabels[i],PrototypeArt.At(item.Home,.70f));
            }
            danceLabel.text=game.DanceDone?"춤 완료":"춤 · F / X";
            songLabel.text=game.SongDone?"노래 완료":"노래 · G / Y";
            danceLabel.color=game.DanceDone?PrototypeArt.Mint:PrototypeArt.Lilac;
            songLabel.color=game.SongDone?PrototypeArt.Mint:PrototypeArt.Peach;
            WorldMarker(exitMarker,PrototypeArt.At(GooGooPrototype.Exit+new Vector2(0,-.77f),.05f));
            WorldMarker(ropeMarker,PrototypeArt.At(GooGooPrototype.Rope,2.55f));
            WorldMarker(danceMarker,PrototypeArt.At(GooGooPrototype.DanceFloor,.31f));
            WorldMarker(songMarker,PrototypeArt.At(GooGooPrototype.SongFloor,.31f));
            current.text = $"조작 중 · 비둘기 {game.KeyboardSlot+1}";
            hint.text = raid ? game.ActionHint(game.Birds[game.KeyboardSlot]) : memory ? "내 번호와 물건을 기억하세요" : "Enter / 패드 Start";
            toast.text=game.Notice;
            toastPanel.gameObject.SetActive(raid && toast.text.Length!=0);
            memoryBar.gameObject.SetActive(memory);
            memoryBar.anchorMax = new Vector2(.22f+.56f*game.MemoryLeft/GooGooPrototype.MemorySeconds,1);
            ShowOverlay(state);
        }

        private void ShowOverlay(GooGooPrototype.RoundState state)
        {
            if (state == GooGooPrototype.RoundState.Memorize || state == GooGooPrototype.RoundState.Raid)
            { overlay.gameObject.SetActive(false); return; }
            overlay.gameObject.SetActive(true);
            bool start = state == GooGooPrototype.RoundState.Ready;
            bool lose = state == GooGooPrototype.RoundState.Barbecue;
            overlayTag.text = start ? "한밤중 골목 작전" : lose ? "작전 실패" : "작전 성공";
            overlayTag.color = lose ? Danger : PrototypeArt.Mint;
            overlayTitle.text = start ? "골목 비둘기단" : lose ? "바비큐 엔딩!" : "전원 반출 완료";
            overlayBody.text = start ? "손이 생긴 비둘기 넷, 오늘은 동네 집을 턴다.\n각자 물건을 3초 동안 기억하고 집 밖으로 옮기세요." : lose ?
                $"네 마리 모두 밧줄에 묶였어요.\n최종 점수 {Signed(game.TeamScore)}점" : $"네 마리가 각자 맡은 물건을 가져왔어요.\n최종 점수 {Signed(game.TeamScore)}점";
            overlayAction.text = start ? "Enter / 패드 Start   작전 시작" : "R / 패드 Start   다시 준비";
        }

        private RectTransform Marker(string name,Vector2 size,out Text label,int fontSize)
        {
            var rect=Panel(name,root,new(.5f,.5f),new(.5f,.5f),-size/2,size/2,SetAlpha(Night,.88f));
            label=Label("",rect,Vector2.zero,Vector2.one,new(3,0),new(-3,0),fontSize,Ink,TextAnchor.MiddleCenter,true);
            return rect;
        }

        private void WorldMarker(RectTransform rect,Vector3 world)
        {
            var point=camera.WorldToScreenPoint(world);
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(root,point,null,out var local)) rect.anchoredPosition=local;
        }

        private static string Signed(int number) => number>0?$"+{number}":number.ToString();

        private static Color SetAlpha(Color color,float alpha) { color.a=alpha; return color; }

        private static RectTransform Panel(string name,RectTransform parent,Vector2 a,Vector2 b,Vector2 low,Vector2 high,Color color)
        {
            var obj = new GameObject(name,typeof(RectTransform),typeof(Image));
            var rect=(RectTransform)obj.transform;
            rect.SetParent(parent,false);
            rect.anchorMin=a; rect.anchorMax=b; rect.offsetMin=low; rect.offsetMax=high;
            var image=obj.GetComponent<Image>(); image.color=color; image.raycastTarget=false;
            return rect;
        }

        private Text Label(string value,RectTransform parent,Vector2 a,Vector2 b,Vector2 low,Vector2 high,int size,Color color,TextAnchor align,bool bold)
        {
            var obj=new GameObject("Label",typeof(RectTransform),typeof(Text));
            var rect=(RectTransform)obj.transform;
            rect.SetParent(parent,false);
            rect.anchorMin=a; rect.anchorMax=b; rect.offsetMin=low; rect.offsetMax=high;
            var text=obj.GetComponent<Text>();
            text.font=font; text.fontSize=size; text.color=color; text.alignment=align; text.text=value;
            text.fontStyle=bold?FontStyle.Bold:FontStyle.Normal;
            text.raycastTarget=false; text.resizeTextForBestFit=true; text.resizeTextMinSize=11; text.resizeTextMaxSize=size;
            return text;
        }
    }
}
