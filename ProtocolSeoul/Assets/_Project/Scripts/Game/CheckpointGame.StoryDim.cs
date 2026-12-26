using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace ProtocolSeoul.Game
{
    // C262 (12/25 사용자): 이벤트 NPC 대사는 대화창 클릭 · Space로만 한 줄씩 넘김 + 이벤트 NPC가 와 있는 동안 작업창을 어둡게.
    //   어두운 곳: 위쪽 바 · 서류 검토 · 단말기 · 판정 (NPC 영역 밖 전부) + 테이블 위 소품 상자. 밝은 곳: NPC · 대화창 · 안내 줄 · 선택지 · 대화 로그 책
    public partial class CheckpointGame
    {
        // ───── 조정값 ─────
        float StoryDimAlpha = 0.85f;             // 어두운 정도 (0 그대로 ~ 1 완전 검정). 글이 희미하게 비침
        const float StoryDimTime = 0.4f;         // 어두워지고 밝아지는 시간 (초)
        const float TalkGap = 0.15f;             // 한 줄이 나온 뒤 이 시간 동안은 눌러도 안 넘어감 (두 줄 건너뜀 방지)
        const float TalkEndGuard = 0.4f;         // 마지막 줄을 넘긴 뒤 이 시간 동안 Space가 검사 모드를 켜지 않음
        const float ChoiceGuard = 0.3f;          // 선택지가 뜬 뒤 이 시간 동안은 클릭 무시 (대화창을 두 번 눌러 저절로 골라지는 것 방지)
        const float PressLeaveDelay = 0.3f;      // 마지막 줄을 누른 뒤 나가기 시작할 때까지 (확인 실행 자동 진행은 LeaveDelay)

        // ───── 대사 넘기기 ─────
        bool _autoTalk;    // 확인 실행만: 예전처럼 시간이 지나면 저절로 넘어감 (멈추지 않게). 사용자 플레이는 늘 false
        bool _talkWaiting; // 한 줄이 떠 있고 누르기를 기다리는 중
        float _talkShownAt, _talkEndAt = -10f, _choiceAt;
        const string TalkLogHint = "대화 로그를 닫으면 대사를 넘길 수 있습니다";
        Text _speaker;     // 대화창 이름표 (스토리 대사 중에만: 플레이어 · 인물 이름 · (장면))
        void SetSpeaker(string who) { if (_speaker != null) _speaker.text = who; }

        void ShowTalkHint()
        {
            _inspectLine.text = LogOpen ? TalkLogHint : TalkLockHint;
            _inspectLine.color = Ui.Pick;
        }

        // 대화창 클릭 · Space 누른 순간: 한 줄만. ESC 메뉴 · 겹친 창 · 대화 로그가 떠 있으면 안 넘어감
        void TalkPress()
        {
            if (!_talkWaiting || _overlay != null || _pause != null || LogOpen) return;
            if (Time.unscaledTime - _talkShownAt < TalkGap) return;
            _talkSkip = true;
        }

        void SpaceKey()
        {
            if (_talking || _dimOn) TalkPress(); // 이벤트 NPC가 와 있는 동안은 검사 모드를 켜지 않음
            else if (Time.unscaledTime - _talkEndAt >= TalkEndGuard) ToggleInspect();
        }

        IEnumerator WaitLine(string text)
        {
            float auto = Mathf.Clamp(text.Length * TalkPerChar, TalkMin, TalkMax) * GameSettings.TalkScale; // _autoTalk일 때만 씀
            _talkSkip = false;
            _talkWaiting = true;
            _talkShownAt = Time.unscaledTime;
            for (float t = 0f; !_talkSkip && (!_autoTalk || t < auto); t += Time.deltaTime)
            {
                ShowTalkHint();
                yield return null;
            }
            EndLineWait();
        }

        void EndLineWait()
        {
            if (_talkWaiting) _inspectLine.text = "";
            _talkWaiting = false;
        }

        // ───── 작업창 어둡게 ─────
        bool _dimOn;      // 어두워야 하는지 (목표)
        float _dimU;      // 지금 0 밝음 ~ 1 어두움
        Image[] _dims;
        void SetDim(bool on) => _dimOn = on;

        void BuildDim(Transform root)
        {
            _dims = new[] { Ui.Box(root, "StoryDimTop", 0f, 0.95f, 1f, 1f, Color.clear), Ui.Box(root, "StoryDimWork", 0.4f, 0f, 1f, 0.95f, Color.clear) };
            foreach (var d in _dims) { d.raycastTarget = false; d.transform.SetAsLastSibling(); }
            PaintDim();
        }

        // 매 프레임 목표 쪽으로. 스토리 인물이 연달아 오면 목표가 계속 켜져 있어 깜빡이지 않음
        void TickDim()
        {
            float to = _dimOn ? 1f : 0f;
            if (_dims == null || _dimU == to) return;
            _dimU = Mathf.MoveTowards(_dimU, to, Time.deltaTime / StoryDimTime);
            PaintDim();
        }

        void PaintDim()
        {
            float a = StoryDimAlpha * Mathf.SmoothStep(0f, 1f, _dimU);
            foreach (var d in _dims) { d.color = new Color(0f, 0f, 0f, a); d.enabled = a > 0f; }
            // 소품 상자는 모양대로 어둡게: 검정을 덮은 것과 같은 밝기 (선형 색 공간)
            float g = Mathf.LinearToGammaSpace(1f - a);
            if (_boxClosed != null) _boxBtn.image.color = new Color(g, g, g);
        }
    }
}
