using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ProtocolSeoul.Game
{
    // C277 임시통행증 AI 검사 버튼 (받은 기획 3주차 원문, 12일차~ DayConfig.PassAi):
    //   펼친 통행증 오른쪽 아래 모서리의 "AI" 버튼 → 스캔 움직임 → 문제 있는 칸만 빨갛게. 문제가 없으면 변화 없음.
    //   도와주기만 함: 판정 · 실수 · 배급에 영향 없음. 사용 횟수는 저장 파일에만 (AiUse)
    public partial class CheckpointGame
    {
        // ───── 조정값 (원문에 없어 먼저 정함) ─────
        const float AiScanTime = 1.0f; // 스캔 줄이 위에서 아래로 한 번 지나가는 시간 (초)
        static readonly Color AiBlue = new(0.12f, 0.36f, 0.85f);        // 원문 그림의 파란 테두리
        static readonly Color AiRed = new(0.9f, 0.05f, 0.05f);          // 문제 있는 칸
        // 버튼 자리 (통행증 그림 기준 비율): 모서리에 걸침. 도장 칸(오른쪽 끝 0.92)과 안 겹침
        static readonly Vector4 AiBtnBox = new(0.93f, -0.01f, 1.03f, 0.115f);

        AiUse _ai = new();
        Button _aiBtn;                // 펼친 통행증에만 있음 (서류를 닫거나 넘기면 없어짐)
        RectTransform _aiCard;
        Coroutine _aiCo;
        List<Field> _aiFound;         // 이 방문자의 스캔 결과. null = 아직 안 씀. 서류를 닫았다 펼쳐도 남고, 새 방문자가 오면 비움
        readonly List<GameObject> _aiMarks = new();
        bool Scanning => _aiCo != null;

        void BuildAiButton(RectTransform card)
        {
            _aiCard = card;
            var b = AiBtnBox;
            _aiBtn = Ui.Button(card, "AiButton", b.x, b.y, b.z, b.w, "AI", Ui.Paper, AiBlue, 24, PressAi);
            Ui.LineFrame(_aiBtn.transform, "Frame", 3f, AiBlue);
            RefreshAiButton();
            ShowAiMarks();
        }

        void RefreshAiButton() { if (_aiBtn != null) _aiBtn.interactable = !_decided && !Scanning; }

        void PressAi()
        {
            if (_overlay != null || _decided || Scanning || TalkBlocked() || _aiCard == null) return;
            _ai.Press(Day.Day, _vi);
            SaveAiUse();
            HideAiMarks();
            _aiFound = null;
            _aiCo = StartCoroutine(AiScanRun());
            RefreshAiButton();
            Play(_tick);
        }

        IEnumerator AiScanRun()
        {
            // 파란 줄 + 뒤따르는 옅은 띠가 통행증 위를 위 → 아래로 지나감. 클릭은 받지 않음
            var area = Ui.Rect(_aiCard, "AiScan", 0.028f, 0.03f, 0.972f, 0.96f);
            var trail = Ui.Box(area, "Trail", 0, 1, 1, 1, new Color(0.3f, 0.65f, 1f, 0.22f));
            var line = Ui.Box(area, "Line", 0, 1, 1, 1, new Color(0.35f, 0.75f, 1f, 0.95f));
            trail.raycastTarget = line.raycastTarget = false;
            line.rectTransform.offsetMin = new Vector2(0f, -3f); line.rectTransform.offsetMax = new Vector2(0f, 3f);
            for (float t = 0f; t < AiScanTime; t += Time.deltaTime)
            {
                float y = 1f - t / AiScanTime;
                line.rectTransform.anchorMin = new Vector2(0f, y); line.rectTransform.anchorMax = new Vector2(1f, y);
                trail.rectTransform.anchorMin = new Vector2(0f, y); trail.rectTransform.anchorMax = new Vector2(1f, Mathf.Min(1f, y + 0.2f));
                yield return null;
            }
            Destroy(area.gameObject);
            _aiCo = null;
            _aiFound = AiScan.PassProblems(V, Day, _db);
            ShowAiMarks();
            RefreshAiButton();
        }

        // 빨간 표시는 칸 위에 따로 얹음 → 검사 모드 · 매뉴얼 대조의 칸 색과 서로 지우지 않음
        void ShowAiMarks()
        {
            HideAiMarks();
            if (_aiFound == null) return;
            foreach (var c in _cells)
            {
                if (c.Src != Source.TravelPass || c.Bg == null || !_aiFound.Contains(c.Field)) continue;
                var m = Ui.Box(c.Bg.transform, "AiMark", 0, 0, 1, 1, new Color(AiRed.r, AiRed.g, AiRed.b, 0.18f));
                m.raycastTarget = false;
                Ui.LineFrame(m.transform, "AiFrame", 4f, AiRed);
                _aiMarks.Add(m.gameObject);
            }
        }

        void HideAiMarks()
        {
            foreach (var g in _aiMarks) if (g != null) Destroy(g);
            _aiMarks.Clear();
        }

        // 서류를 닫거나 다시 그릴 때: 돌던 스캔을 끊음 (결과 없음. 다시 펼쳐 누르면 됨)
        void StopAiScan()
        {
            if (_aiCo != null) StopCoroutine(_aiCo);
            _aiCo = null;
            _aiBtn = null;
            _aiCard = null;
            _aiMarks.Clear(); // 칸과 함께 지워짐
        }

        // 누를 때마다 저장: ESC 메뉴 저장 지점과 자동 저장 파일에 횟수를 넣음 (껐다 켜도 유지).
        //   첫 방문자를 보는 중의 자동 저장 파일은 원래대로 하루 시작 창 지점
        void SaveAiUse()
        {
            if (_lastSave != null) _lastSave.Ai = _ai.Clone();
            if (_savePath == null) return;
            try { (_vi == 0 || _lastSave == null ? Snapshot(false) : _lastSave).Write(_savePath); }
            catch (Exception ex) { Debug.LogWarning("[Save] 저장 실패: " + ex.Message); }
        }
    }

    // 덮개에서 한 곳만 마우스를 아래로 통과시킴 (C277: 매뉴얼 항목을 고른 동안 테이블을 덮는 투명 칸 아래의 AI 버튼)
    public class HoleHit : MonoBehaviour, ICanvasRaycastFilter
    {
        public Func<RectTransform> Hole;
        public bool IsRaycastLocationValid(Vector2 sp, Camera cam)
        {
            var h = Hole?.Invoke();
            return h == null || !h.gameObject.activeInHierarchy || !RectTransformUtility.RectangleContainsScreenPoint(h, sp, cam);
        }
    }
}
