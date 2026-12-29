using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace ProtocolSeoul.Game
{
    // 메인 메뉴 · 저장 칸 · 시작 화면 · 세이브 · ESC 메뉴 · 설정 창 (C218에서 CheckpointGame.cs에서 옮김, 내용 그대로)
    public partial class CheckpointGame
    {
        // ───────────── 메인 메뉴 (새 게임 · 이어 하기 · 종료, 4차 회의 261201 안건 5, C187) ─────────────
        // 새 게임 → 일차 선택 화면 (QA가 원하는 일차부터, 가정). 이어 하기 → 저장 파일의 일차 · 방문자부터. 옵션 메뉴 없음 (회의 결정)
        bool _inMenu; // 메인 메뉴 · 일차 선택 화면이 떠 있음 → ESC 메뉴를 열지 않음

        SaveData LoadSave()
        {
            var save = SaveData.Load(_savePath);
            return save != null && save.DayIndex < _days.Count ? save : null;
        }

        static string SaveWhere(SaveData s) => s.InDay
            ? (s.VisitorIndex >= s.VisitorCount ? $"{Fmt.DayName(s.DayIndex + 1)} 정산" : $"{Fmt.DayName(s.DayIndex + 1)} · {s.VisitorIndex + 1}번째 방문자") // C191: "N주차 N일", 방문자 수(전체 몇 명) 뺌
            : $"{Fmt.DayName(s.DayIndex + 1)} 시작";

        // C196: 메인 메뉴 4버튼 (새 게임 · 이어 하기 · 불러오기 · 종료). 이어 하기 = 자동 저장 · 저장 칸 중 가장 최근 파일
        void ShowMainMenu()
        {
            int latest = LatestSlot();
            var save = latest < 0 ? null : LoadSlot(latest);
            bool any = save != null || Enumerable.Range(0, SlotCount + 1).Any(k => LoadSlot(k) != null);
            var o = OpenOverlay();
            _inMenu = true;
            _slotRoot = null;
            var panel = Ui.Box(o, "Panel", 0.3f, 0.1f, 0.7f, 0.9f, Ui.Booth);
            var t = panel.transform;
            Ui.Shrink(Ui.Label(t, "Title", 0.05f, 0.84f, 0.95f, 0.96f, "프로토콜: 서울 생존 구역", 52, Ui.Light, TextAnchor.MiddleCenter), 30);
            Ui.Button(t, "NewGame", 0.2f, 0.69f, 0.8f, 0.81f, "새 게임", Ui.PassGreen, Color.white, 36, () => ShowStartScreen(true));
            var cont = Ui.Button(t, "Continue", 0.2f, 0.54f, 0.8f, 0.66f, "이어 하기", new Color(0.25f, 0.35f, 0.55f), Color.white, 36, () => { if (save != null) LoadGame(save); });
            cont.interactable = save != null;
            if (save == null) cont.GetComponent<Image>().color = Ui.Disabled;
            Ui.Shrink(Ui.Label(t, "Where", 0.05f, 0.42f, 0.95f, 0.53f,
                save == null ? "저장된 게임 없음" : $"가장 최근: {SlotName(latest)} · {SaveWhere(save)}\n저장 {save.SavedAt}", 26, save == null ? new Color(0.7f, 0.7f, 0.7f) : Ui.Pick, TextAnchor.MiddleCenter), 20);
            var load = Ui.Button(t, "Load", 0.2f, 0.27f, 0.8f, 0.39f, "불러오기", new Color(0.3f, 0.4f, 0.45f), Color.white, 36, () => ShowSlotList(false, ShowMainMenu));
            load.interactable = any;
            if (!any) load.GetComponent<Image>().color = Ui.Disabled;
            Ui.Button(t, "Quit", 0.2f, 0.08f, 0.8f, 0.2f, "종료", new Color(0.35f, 0.3f, 0.3f), Color.white, 36, QuitGame);
        }

        // ───────────── 저장 칸 (C196, 쯔꾸르식 세이브 · 로드) ─────────────
        // 칸 0 = 자동 저장 (예전 save.json 그대로, 일차 시작 · 방문자 처리 뒤 덮어씀). 칸 1~3 = 직접 저장 (ESC 메뉴 저장만 씀, 자동 저장이 덮어쓰지 않음)
        // 파일: 자동 저장 파일과 같은 폴더의 save_slot1~3.json. 저장 파일을 쓰지 않는 확인 실행(_savePath null)에는 칸 없음
        const int SlotCount = 3;

        string SlotPath(int k) => _savePath == null ? null
            : k == 0 ? _savePath
            : Path.Combine(Path.GetDirectoryName(_savePath) ?? "", $"save_slot{k}.json");

        SaveData LoadSlot(int k)
        {
            var s = SaveData.Load(SlotPath(k));
            return s != null && s.DayIndex < _days.Count ? s : null;
        }

        static string SlotName(int k) => k == 0 ? "자동 저장" : $"칸 {k}";

        // 자동 저장 · 칸 1~3 중 파일을 가장 최근에 쓴 칸 (없으면 -1)
        int LatestSlot()
        {
            int best = -1;
            DateTime bestAt = DateTime.MinValue;
            for (int k = 0; k <= SlotCount; k++)
            {
                if (LoadSlot(k) == null) continue;
                var at = File.GetLastWriteTimeUtc(SlotPath(k));
                if (best < 0 || at > bestAt) { best = k; bestAt = at; }
            }
            return best;
        }

        // 칸 글: "N주차 N일 · K번째 방문자 · 저장 시각". 빈 칸은 "비어 있음"
        // 가정: 전체 방문자 수(M)는 뺌 — 4차 회의 261201 안건 2 "방문자 수 표시는 뺀다" · C191 저장 위치 글과 같게
        static string SlotText(SaveData s) => s == null ? "비어 있음" : $"{SaveWhere(s)} · {s.SavedAt}";

        // 칸 목록 (save: 저장할 칸 고르기 = 칸 1~3 / 불러오기 = 자동 저장 + 칸 1~3). 메인 메뉴에서는 겹친 창, 게임 중에는 ESC 메뉴 안
        // back: 뒤로 버튼 · 저장 뒤 돌아갈 곳
        Transform _slotRoot; // 지금 떠 있는 칸 목록 (확인 실행용)
        void ShowSlotList(bool save, Action back)
        {
            Transform host = _pause != null ? PauseFrame() : OpenOverlay();
            if (_pause == null) _inMenu = true;
            var panel = Ui.Box(host, "SlotPanel", 0.2f, 0.12f, 0.8f, 0.88f, Ui.Booth);
            var t = panel.transform;
            _slotRoot = t;
            Ui.Label(t, "Title", 0.05f, 0.86f, 0.95f, 0.97f, save ? "저장할 칸 고르기" : "불러올 칸 고르기", 44, Ui.Light, TextAnchor.MiddleCenter);
            int first = save ? 1 : 0;
            float top = 0.83f, h = 0.14f, gap = 0.025f;
            for (int k = first; k <= SlotCount; k++)
            {
                int slot = k;
                var s = LoadSlot(k);
                float y1 = top - (k - first) * (h + gap);
                var b = Ui.Button(t, k == 0 ? "SlotAuto" : $"Slot{k}", 0.06f, y1 - h, 0.94f, y1, $"{SlotName(k)}    {SlotText(s)}",
                    s == null ? new Color(0.28f, 0.28f, 0.3f) : new Color(0.25f, 0.35f, 0.55f), Color.white, 30,
                    () => { if (save) PickSaveSlot(slot, back); else if (LoadSlot(slot) is SaveData ls) LoadFromSlot(ls); });
                Ui.Shrink(b.GetComponentInChildren<Text>(), 20);
                if (!save && s == null) { b.interactable = false; b.GetComponent<Image>().color = Ui.Disabled; }
            }
            _slotMsg = Ui.Shrink(Ui.Label(t, "SlotMsg", 0.05f, 0.15f, 0.95f, 0.24f, "", 26, Ui.Pick, TextAnchor.MiddleCenter), 20);
            Ui.Button(t, "Back", 0.35f, 0.03f, 0.65f, 0.13f, "뒤로", new Color(0.35f, 0.3f, 0.3f), Color.white, 32, back);
        }
        Text _slotMsg;

        // 저장할 칸을 고름: 빈 칸이면 바로 저장, 차 있으면 덮어쓸지 한 번 확인
        void PickSaveSlot(int k, Action back)
        {
            var old = LoadSlot(k);
            if (old == null) { SaveSlotNow(k, back); return; }
            if (_pause == null) return;
            var panel = Ui.Box(PauseFrame(), "ConfirmPanel", 0.3f, 0.3f, 0.7f, 0.7f, new Color(0.12f, 0.12f, 0.15f));
            var t = panel.transform;
            _slotRoot = t;
            Ui.Shrink(Ui.Label(t, "Ask", 0.05f, 0.45f, 0.95f, 0.92f, $"{SlotName(k)}에 덮어쓸까요?\n지금: {SlotText(old)}", 30, Ui.Light, TextAnchor.MiddleCenter), 20);
            Ui.Button(t, "Yes", 0.1f, 0.08f, 0.45f, 0.32f, "덮어쓰기", Ui.DenyRed, Color.white, 32, () => SaveSlotNow(k, back));
            Ui.Button(t, "No", 0.55f, 0.08f, 0.9f, 0.32f, "취소", new Color(0.35f, 0.3f, 0.3f), Color.white, 32, () => ShowSlotList(true, back));
        }

        void SaveSlotNow(int k, Action back)
        {
            string where = ManualSave(k);
            ShowSlotList(true, back);
            if (_slotMsg == null) return;
            _slotMsg.text = where != null ? $"{SlotName(k)}에 저장됨: {where}" : "저장하지 못함";
            _slotMsg.color = where != null ? Ui.Pick : new Color(1f, 0.55f, 0.5f);
            Play(_tick);
        }

        // 불러오기: 게임 중이면 대사 · 움직임 · 서류 · ESC 메뉴를 닫고 그 칸 지점부터
        void LoadFromSlot(SaveData s)
        {
            ClosePause();
            StopTalk();
            StopWalk();
            CloseDoc();
            LoadGame(s);
        }

        void QuitGame()
        {
            Time.timeScale = 1f;
            Debug.Log("[Menu] 종료");
            Application.Quit();
        }

        // ───────────── 시작 화면 (일차 선택 · 이어 하기) ─────────────
        // fromMenu: 메인 메뉴의 새 게임에서 옴 → 이어 하기 대신 뒤로 버튼. 확인 실행이 부르는 ShowStartScreen()은 예전 그대로

        void ShowStartScreen() => ShowStartScreen(false);

        void ShowStartScreen(bool fromMenu)
        {
            var save = fromMenu ? null : LoadSave();
            var o = OpenOverlay();
            _inMenu = true;
            var panel = Ui.Box(o, "Panel", 0.22f, 0.2f, 0.78f, 0.8f, Ui.Booth);
            var t = panel.transform;
            Ui.Label(t, "Title", 0.06f, 0.84f, 0.94f, 0.96f, "시작할 일차 선택", 46, Ui.Light, TextAnchor.MiddleCenter);
            // 일차 버튼: 고른 일차의 안내 화면부터 (앞 일차를 하지 않음). 누적 배급 0, 강00 이벤트 선택 없음으로 시작
            // C149: 한 줄 5개씩 (1~5 · 6~10일차). 10개를 한 줄에 두면 버튼 폭이 좁아 "10일차" 글자가 작아짐
            int n = _days.Count, cols = Mathf.Min(n, 5), lines = (n + cols - 1) / cols;
            float gap = 0.025f, x0 = 0.06f, w = (0.88f - gap * (cols - 1)) / cols;
            float rowH = lines > 2 ? 0.12f : 0.15f, rowGap = lines > 2 ? 0.02f : 0.03f, top = 0.8f; // C276: 15일차까지 세 줄 → 아래 저장 안내 자리
            for (int i = 0; i < n; i++)
            {
                int k = i;
                float x = x0 + (i % cols) * (w + gap), y1 = top - (i / cols) * (rowH + rowGap);
                Ui.Shrink(Ui.Button(t, $"Day{_days[i].Day}", x, y1 - rowH, x + w, y1, _days[i].DayName, Ui.PassGreen, Color.white, 36, () => { if (fromMenu) NewGameSeed(); ChooseDay(k); }).GetComponentInChildren<Text>(), 20);
            }
            float below = top - lines * (rowH + rowGap); // 버튼 줄 아래 (10일차면 0.44)
            if (fromMenu)
            {
                Ui.Button(t, "Back", 0.3f, 0.05f, 0.7f, 0.2f, "뒤로", new Color(0.35f, 0.3f, 0.3f), Color.white, 32, ShowMainMenu);
                return;
            }
            if (save == null)
            {
                Ui.Label(t, "NoSave", 0.06f, 0.1f, 0.94f, below, "저장된 게임 없음", 26, new Color(0.7f, 0.7f, 0.7f), TextAnchor.MiddleCenter);
                return;
            }
            string where = SaveWhere(save);
            Ui.Shrink(Ui.Label(t, "Where", 0.06f, 0.26f, 0.94f, Mathf.Min(0.46f, below), $"저장된 게임: {where}\n저장 {save.SavedAt}", 26, Ui.Pick, TextAnchor.MiddleCenter), 16);
            Ui.Button(t, "Continue", 0.3f, 0.05f, 0.7f, 0.23f, "이어 하기", new Color(0.25f, 0.35f, 0.55f), Color.white, 32, () => LoadGame(save));
        }

        // 고른 일차부터 새로 시작. 안내 화면이 뜨면 그 일차 시작으로 자동 저장 (저장 파일을 덮어씀)
        void ChooseDay(int index)
        {
            CloseOverlay();
            _inMenu = false;
            _dayIndex = Mathf.Clamp(index, 0, _days.Count - 1);
            _runTotal = 0;
            _jinChoice = null; _kangChoice = null; _kangSuicide = false;
            _w2 = new Week2State();
            _ai = new AiUse(); // C277
            ClearBooth();
            _introDirect = true; // C229: 바로 들어온 날 → 하루 시작 창에 그날 규칙 전체
            ShowDayIntro();
        }

        // C226 (받은 QA 261222 버그 7): 처음으로 → 새 게임 → 일차 선택 때 하루 시작 창 뒤로 이전 판 방문자 · 대사 · 시계 · 서류가 비침 →
        //   일차를 고르면 검문소를 처음 켰을 때처럼 비움 (근무 시작 때 ShowVisitor가 다시 채움)
        void ClearBooth()
        {
            StopTalk();
            StopWalk();
            CloseDoc();
            CloseToolBox();
            if (_dropCo != null) { StopCoroutine(_dropCo); _dropCo = null; }
            Ui.Clear(_boothFace);
            if (_queue != null) Ui.Clear(_queue); // C280
            FaceView.LastTop = null; FaceView.LastTopImage = null;
            Ui.Clear(_tray);
            _smallDocs.Clear();
            _docKinds.Clear();
            Ui.Clear(_termContent);
            ClearLog();
            SetLog(false);
            StopSpeechTimer(); // C235
            SetBand(false);
            _speech.text = "";
            SetSpeaker("");
            _counter.text = "";
            _clock.text = ClockText(0);
            _nextBtn.gameObject.SetActive(false);
            if (_boxArea != null) _boxArea.gameObject.SetActive(false);
        }

        // ───────────── 세이브 (자동 저장 · 이어 하기) ─────────────

        string _savePath;
        string _dayJinChoice; // 이 일차 방문자를 만들 때의 진00 처분 (불러올 때 같은 방문자를 다시 만듦)

        // 마지막 저장 지점 (자동 저장 · 근무 시작 · 불러오기). ESC 메뉴 "저장"은 이 지점을 지금 시각으로 다시 씀 (C187):
        //   방문자를 보는 중에 저장하면 그 방문자부터 다시 (판정 · 선택 도중 상태는 저장 구조에 없음, 가정)
        SaveData _lastSave;

        void AutoSave(bool inDay)
        {
            _lastSave = Snapshot(inDay);
            if (_savePath == null) return;
            try { _lastSave.Write(_savePath); }
            catch (Exception ex) { Debug.LogWarning("[Save] 저장 실패: " + ex.Message); }
        }

        SaveData Snapshot(bool inDay)
        {
            var s = new SaveData
            {
                SavedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                DayIndex = _dayIndex,
                InDay = inDay,
                VisitorIndex = inDay ? _vi : 0,
                VisitorCount = inDay ? _visitors.Count : 0,
                Seed = _seed,
                Draw = inDay ? _draw : SaveData.CurrentDraw,
                RunTotal = _runTotal,
                JinChoice = _jinChoice ?? "",
                DayJinChoice = inDay ? _dayJinChoice ?? "" : "",
                KangChoice = _kangChoice.HasValue ? (int)_kangChoice.Value : -1,
                KangSuicide = _kangSuicide,
                Week2 = _w2.Clone(),
                Ai = _ai.Clone(),
            };
            if (inDay)
            {
                var chosen = Enumerable.Repeat(-1, _vi).ToArray();
                foreach (var e in _ledger.Entries)
                {
                    int i = _visitors.IndexOf(e.Visitor);
                    if (i >= 0 && i < _vi) chosen[i] = (int)e.Chosen;
                }
                s.Chosen = chosen;
            }
            return s;
        }

        // ESC 메뉴 "저장" → 칸 k (C196: 칸 1~3, 자동 저장 파일은 쓰지 않음): 성공하면 저장한 곳 글자, 실패하면 null
        string ManualSave(int k)
        {
            string path = SlotPath(k);
            if (path == null) return null;
            var src = _lastSave ?? Snapshot(_visitors != null);
            var s = SaveData.FromJson(src.ToJson()); // 복사본 (_lastSave 시각을 바꾸지 않음)
            s.SavedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            try { s.Write(path); }
            catch (Exception ex) { Debug.LogWarning("[Save] 저장 실패: " + ex.Message); return null; }
            Debug.Log($"[Save] 수동 저장 {SlotName(k)} {SaveWhere(s)} → {path}");
            return SaveWhere(s);
        }

        // ───────────── ESC 메뉴 (나가기 · 저장 · 처음으로, 4차 회의 261201 안건 5, C187) ─────────────
        // 게임 중 Esc: 열기 / 다시 Esc: 닫기. 열린 동안 시간 멈춤 (Time.timeScale 0) · 뒤 화면 입력 막음.
        // 서류가 확대돼 있으면 Esc는 예전처럼 서류부터 닫음. 메인 메뉴 · 일차 선택 화면에서는 열지 않음
        bool _escMenuOn = true;
        RectTransform _pause;

        // C196: ESC 메뉴 4버튼 (저장 · 불러오기 · 처음으로 · 나가기). 저장 · 불러오기는 메뉴 안에서 칸 고르기로 바뀜 (Esc: 칸 고르기 → 메뉴 → 닫기)
        RectTransform _pauseFrame;
        bool _pauseSub; // 칸 고르기 · 덮어쓰기 확인이 떠 있음

        void OpenPause()
        {
            if (_pause != null) return;
            _pause = (RectTransform)Ui.Box(_canvas, "EscMenu", 0, 0, 1, 1, Ui.Dim).transform;
            _pauseFrame = Frame(_pause);
            ShowPauseMain();
            _pause.SetAsLastSibling();
            Time.timeScale = 0f;
        }

        // ESC 메뉴 판을 비우고 돌려줌 (지운 것은 바로 숨기고 떼어 냄 → 같은 프레임 버튼 찾기에 안 걸림)
        RectTransform PauseFrame()
        {
            if (_pauseFrame == null) return null;
            for (int i = _pauseFrame.childCount - 1; i >= 0; i--)
            {
                var c = _pauseFrame.GetChild(i);
                c.gameObject.SetActive(false);
                c.SetParent(null, false);
                Destroy(c.gameObject);
            }
            _slotMsg = null;
            _slotRoot = null;
            if (_settingsRoot != null) GameSettings.Save(); // 설정 창을 떠날 때 저장 (슬라이더 끄는 중에는 값만 바꿈)
            _settingsRoot = null;
            _pauseSub = true;
            return _pauseFrame;
        }

        void ShowPauseMain()
        {
            var f = PauseFrame();
            if (f == null) return;
            _pauseSub = false;
            // C214: 6버튼 (계속하기 · 저장 · 불러오기 · 설정 · 처음으로 · 나가기). 처음으로 = 메인 메뉴로
            var panel = Ui.Box(f, "Panel", 0.35f, 0.08f, 0.65f, 0.92f, Ui.Booth);
            var t = panel.transform;
            Ui.Label(t, "Title", 0.05f, 0.89f, 0.95f, 0.98f, "메뉴", 46, Ui.Light, TextAnchor.MiddleCenter);
            bool canSave = _savePath != null;
            float top = 0.87f, h = 0.095f, gap = 0.025f;
            Button Row(int i, string name, string label, Color c, Action click) => Ui.Button(t, name, 0.15f, top - i * (h + gap) - h, 0.85f, top - i * (h + gap), label, c, Color.white, 34, click);
            Row(0, "Resume", "계속하기", Ui.PassGreen, ClosePause);
            Row(1, "Save", "저장", new Color(0.3f, 0.4f, 0.45f), () => ShowSlotList(true, ShowPauseMain)).interactable = canSave;
            Row(2, "Load", "불러오기", new Color(0.3f, 0.4f, 0.45f), () => ShowSlotList(false, ShowPauseMain)).interactable = canSave;
            Row(3, "Settings", "설정", new Color(0.3f, 0.4f, 0.45f), ShowSettings);
            Row(4, "Home", "처음으로", new Color(0.25f, 0.35f, 0.55f), GoHome);
            Row(5, "Quit", "나가기", new Color(0.35f, 0.3f, 0.3f), QuitGame);
            Ui.Label(t, "Hint", 0.05f, 0.02f, 0.95f, 0.13f, "Esc: 게임으로 돌아가기", 22, new Color(0.7f, 0.7f, 0.7f), TextAnchor.MiddleCenter);
        }

        // ───────────── C214 설정 창 (ESC 메뉴 "설정") ─────────────
        // 전체 음량 · 배경음 · 효과음 (슬라이더) · 말풍선 속도 (느림 · 보통 · 빠름) · 화면 모드 (전체 화면 · 창) · 해상도 (◀ ▶). 바꾸면 바로 적용 · PlayerPrefs 저장
        // Esc · 뒤로: ESC 메뉴로. 계속하기: 게임으로 (ESC 메뉴처럼 시간 멈춤 유지)
        bool _screenLocked; // -shots · -window 실행: 화면 모드 · 해상도는 값만 저장하고 창은 그대로
        Transform _settingsRoot; // 지금 떠 있는 설정 창 (확인 실행용)
        readonly Dictionary<string, Slider> _settingSliders = new();

        void ShowSettings()
        {
            var f = PauseFrame();
            if (f == null) return;
            _settingSliders.Clear();
            var panel = Ui.Box(f, "SettingsPanel", 0.25f, 0.08f, 0.75f, 0.92f, Ui.Booth);
            var t = panel.transform;
            _settingsRoot = t;
            Ui.Label(t, "Title", 0.05f, 0.89f, 0.95f, 0.98f, "설정", 46, Ui.Light, TextAnchor.MiddleCenter);
            float top = 0.86f, h = 0.09f, gap = 0.035f;
            float Y1(int i) => top - i * (h + gap);
            float Y0(int i) => Y1(i) - h;
            void RowName(int i, string text) => Ui.Label(t, $"Name{i}", 0.05f, Y0(i), 0.3f, Y1(i), text, 30, Ui.Light, TextAnchor.MiddleLeft);
            void Volume(int i, string key, string text, float v, Action<float> set)
            {
                RowName(i, text);
                var val = Ui.Label(t, $"{key}Value", 0.82f, Y0(i), 0.95f, Y1(i), $"{Mathf.RoundToInt(v * 100)}%", 28, Ui.Pick, TextAnchor.MiddleRight);
                _settingSliders[key] = Ui.Slider(t, key, 0.32f, Y0(i), 0.8f, Y1(i), v, Ui.PassGreen, x =>
                {
                    set(x);
                    val.text = $"{Mathf.RoundToInt(x * 100)}%";
                    GameSettings.ApplyAudio(_audio);
                });
            }
            // 여러 칸 중 하나 고르기: 고른 칸은 초록, 나머지 회색
            void Choice(int i, string text, string[] names, string[] labels, int picked, Action<int> pick)
            {
                RowName(i, text);
                float x0 = 0.32f, w = (0.95f - x0 - 0.02f * (names.Length - 1)) / names.Length;
                for (int k = 0; k < names.Length; k++)
                {
                    int kk = k;
                    Ui.Button(t, names[k], x0 + k * (w + 0.02f), Y0(i), x0 + k * (w + 0.02f) + w, Y1(i), labels[k],
                        k == picked ? Ui.PassGreen : new Color(0.3f, 0.3f, 0.32f), Color.white, 28, () => { pick(kk); GameSettings.Save(); Play(_tick); ShowSettings(); });
                }
            }
            Volume(0, "Master", "전체 음량", GameSettings.Master, x => GameSettings.Master = x);
            Volume(1, "Bgm", "배경음", GameSettings.Bgm, x => GameSettings.Bgm = x);
            Volume(2, "Sfx", "효과음", GameSettings.Sfx, x => GameSettings.Sfx = x);
            Choice(3, "말풍선 속도", new[] { "TalkSlow", "TalkNormal", "TalkFast" }, GameSettings.TalkNames, GameSettings.TalkSpeed, k => GameSettings.TalkSpeed = k);
            Choice(4, "화면 모드", new[] { "Fullscreen", "Windowed" }, new[] { "전체 화면", "창" }, GameSettings.Fullscreen ? 0 : 1, k =>
            {
                GameSettings.Fullscreen = k == 0;
                if (!_screenLocked) GameSettings.ApplyScreen();
            });
            // 해상도: ◀ 지금 크기 ▶
            RowName(5, "해상도");
            var list = GameSettings.Resolutions();
            var cur = GameSettings.Resolution;
            int ri = list.IndexOf(cur);
            void Step(int d)
            {
                var r = list[Mathf.Clamp(ri + d, 0, list.Count - 1)];
                GameSettings.ResW = r.x; GameSettings.ResH = r.y;
                GameSettings.Save();
                if (!_screenLocked) GameSettings.ApplyScreen();
                Play(_tick);
                ShowSettings();
            }
            Ui.Button(t, "ResPrev", 0.32f, Y0(5), 0.42f, Y1(5), "◀", new Color(0.3f, 0.3f, 0.32f), Color.white, 30, () => Step(-1)).interactable = ri > 0;
            Ui.Label(t, "ResValue", 0.43f, Y0(5), 0.84f, Y1(5), $"{cur.x} × {cur.y}", 30, Ui.Pick, TextAnchor.MiddleCenter);
            Ui.Button(t, "ResNext", 0.85f, Y0(5), 0.95f, Y1(5), "▶", new Color(0.3f, 0.3f, 0.32f), Color.white, 30, () => Step(1)).interactable = ri < list.Count - 1;
            Ui.Button(t, "Back", 0.12f, 0.04f, 0.47f, 0.13f, "뒤로", new Color(0.35f, 0.3f, 0.3f), Color.white, 32, ShowPauseMain);
            Ui.Button(t, "Resume", 0.53f, 0.04f, 0.88f, 0.13f, "계속하기", Ui.PassGreen, Color.white, 32, ClosePause);
        }

        void ClosePause()
        {
            if (_pause != null) Destroy(_pause.gameObject);
            _pause = null;
            _pauseFrame = null;
            _pauseSub = false;
            _slotMsg = null;
            _slotRoot = null;
            if (_settingsRoot != null) GameSettings.Save();
            _settingsRoot = null;
            Time.timeScale = 1f;
        }

        // 처음으로: 진행 중인 대사 · 퇴장 · 입장 움직임을 멈추고 메인 메뉴. 저장은 하지 않음 (마지막 자동 · 수동 저장이 이어 하기)
        void GoHome()
        {
            ClosePause();
            StopTalk();
            StopWalk();
            CloseDoc();
            ShowMainMenu();
        }

        // 시작 화면의 "이어 하기"
        void LoadGame(SaveData s)
        {
            CloseOverlay();
            _inMenu = false;
            _lastSave = s;
            _seed = s.Seed;
            _dayIndex = s.DayIndex;
            _runTotal = s.RunTotal;
            _kangSuicide = s.KangSuicide;
            _w2 = s.Week2 != null ? s.Week2.Clone() : new Week2State();
            _ai = s.Ai != null ? s.Ai.Clone() : new AiUse(); // C277
            if (!s.InDay)
            {
                _jinChoice = s.JinChoice == "" ? null : s.JinChoice;
                _introDirect = true; // C229: 불러와서 일차 시작 창부터 → 그날 규칙 전체
                ShowDayIntro();
                return;
            }
            // 그 일차 방문자를 만들던 때와 같은 조건으로 다시 만든 뒤, 저장된 판정을 차례로 다시 적음
            _jinChoice = s.DayJinChoice == "" ? null : s.DayJinChoice;
            _draw = s.Draw; // C293
            SetupDay();
            _jinChoice = s.JinChoice == "" ? null : s.JinChoice;
            _kangChoice = s.KangChoice < 0 ? null : (Verdict)s.KangChoice;
            int upto = Mathf.Min(s.VisitorIndex, _visitors.Count);
            for (int i = 0; i < upto; i++)
            {
                var v = _visitors[i];
                if (v.Story == VisitorGenerator.KangThanks) { _kangThanked = true; _ledger.Bonus += DayLedger.KangThanksBonus; continue; }
                if (IsWeek2(v)) continue; // 2주차 스토리 선택은 저장된 _w2에 이미 있음 (C147)
                if (i < s.Chosen.Length && s.Chosen[i] >= 0) _ledger.Record(v, (Verdict)s.Chosen[i]);
            }
            _vi = upto;
            if (_vi >= _visitors.Count) ShowSettlement();
            else ShowVisitor();
        }

        void Update()
        {
            // 클릭한 버튼이 "선택됨"으로 남으면 Space가 그 버튼을 다시 누름 → 선택을 계속 비움
            var es = EventSystem.current;
            if (es != null && es.currentSelectedGameObject != null) es.SetSelectedGameObject(null);
            FitScreen();
            TickDim(); // C262
            if (_pause != null && _pause.GetSiblingIndex() != _pause.parent.childCount - 1) _pause.SetAsLastSibling(); // ESC 메뉴는 늘 맨 위
            var kb = Keyboard.current;
            if (kb == null) return;
            bool free = _overlay == null && _pause == null;
            if (kb.spaceKey.wasPressedThisFrame && free) SpaceKey(); // C262: 스토리 대사 중이면 다음 줄, 아니면 검사 모드
            if (kb.tabKey.wasPressedThisFrame && free) SetLog(!LogOpen);
            if (kb.escapeKey.wasPressedThisFrame) { OnEsc(); _escCount++; }
            if (kb.f11Key.wasPressedThisFrame) ToggleFullScreen();
            if ((kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) && _pause == null) NextByKey();
        }

        // Esc 순서 (C214): ESC 메뉴 · 설정 창이 떠 있으면 한 단계 뒤로 → 서류 · 소품 상자 · 대화 로그가 열려 있으면 그것만 닫기 → 아무것도 없으면 ESC 메뉴
        int _escCount; // 확인 실행: 실제 Esc 키가 먹었는지
        void OnEsc()
        {
            if (_pause != null) { if (_pauseSub) ShowPauseMain(); else ClosePause(); } // C196: 칸 고르기 · 설정 → 메뉴 → 닫기
            else if (_overlay == null && DocOpen) { CloseDoc(); Play(_tick); }
            else if (_overlay == null && ToolBoxOpen) { CloseToolBox(); Play(_tick); } // C211 펼친 소품 상자
            else if (_overlay == null && LogOpen) { SetLog(false); Play(_tick); } // C214 열린 대화 로그도 먼저 닫음
            else if (_escMenuOn && !_inMenu) OpenPause();
        }

        // "다음 방문자" 단축키 Enter (4차 회의 261124 안건 1 편의 기능, C086). 키 종류는 가정.
        // 버튼이 보이고 누를 수 있을 때만 버튼과 같은 Next() — 판정 전 · 스토리 대사 중 · 겹친 창(정산 등)에서는 안 먹음
        bool NextKeyReady => _nextBtn.gameObject.activeInHierarchy && _nextBtn.interactable && _overlay == null && !_talking;
        void NextByKey()
        {
            if (NextKeyReady) Next();
        }

        // F11: 전체 화면 ↔ 창. C214: 설정 창 화면 모드와 같은 값을 바꾸고 저장 (창 크기 = 설정 창 해상도, 모니터 크기면 모니터의 80%)
        void ToggleFullScreen()
        {
            GameSettings.Fullscreen = Screen.fullScreenMode == FullScreenMode.Windowed;
            GameSettings.Save();
            GameSettings.ApplyScreen();
            if (_settingsRoot != null) ShowSettings();
        }

        // 화면 비율이 달라도 16:9 판(1920×1080 기준)을 통째로 키우고 줄임 → 남는 곳은 검은 띠.
        // 4:3·울트라와이드에서 칸이 눌려 글자가 줄바꿈되던 문제 방지.
        CanvasScaler _scaler;
        float _lastAspect;
        void FitScreen()
        {
            float aspect = Screen.width / (float)Mathf.Max(1, Screen.height);
            if (_scaler == null || Mathf.Approximately(aspect, _lastAspect)) return;
            _lastAspect = aspect;
            _scaler.matchWidthOrHeight = aspect < 16f / 9f ? 0f : 1f;
        }
    }
}
