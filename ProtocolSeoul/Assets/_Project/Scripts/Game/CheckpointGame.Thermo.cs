using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace ProtocolSeoul.Game
{
    // C260 (12/25 사용자): 온도계를 쓰면 상자가 닫히고, 온도계가 테이블 상자에서 나와 방문자 이마 옆에서 잰 뒤 화면에 색 · 숫자가 나오고 상자로 돌아감.
    //   결과 글 · 대화 로그 · 소리는 숫자가 나올 때 (전: 누른 순간). 그림은 받은 thermo_normal · high · fever 그대로, 재는 동안은 화면을 어둡게 덮어 색 · 숫자를 가림
    public partial class CheckpointGame
    {
        // ───── 조정값 (초). 누름 → 숫자 = Go + Hold, 전체 = 네 값의 합 (3초 이내) ─────
        const float ThermoGoTime = 0.65f;   // 상자 → 이마 옆
        const float ThermoHoldTime = 0.5f;  // 멈춰서 잼 (화면 꺼짐)
        const float ThermoShowTime = 1.2f;  // 색 · 숫자 보임
        const float ThermoBackTime = 0.45f; // 이마 옆 → 상자
        // 크기 · 자리 (1920×1080 기준 px)
        const float ThermoWidth = 215f;     // 온도계 그림 폭
        const float ThermoGap = 6f;         // 측정구 끝 ~ 머리 옆선
        const float ThermoStartScale = 0.42f, ThermoStartTilt = -25f; // 상자에서 나올 때 크기 · 기울기 (상자 뒤에 가려지는 크기)
        const float ThermoArtW = 573f, ThermoArtH = 655f; // 받은 그림 크기
        const float ThermoMuzzleY = 110f;   // 그림 속 측정구 가운데 (위에서)

        RectTransform _thermoHand; // 움직이는 온도계. 기준점(pivot) = 측정구 끝
        Image _thermoHandPic, _thermoHandOff;
        Text _thermoHandLcd;
        Coroutine _thermoCo;
        float _thermoT0; // 움직임이 시작된 시각 (확인 실행이 읽음)
        bool Measuring => _thermoCo != null; // 재는 중: 판정 · 서류 · 검사 모드 · 로그 · 상자 잠금 (TalkBlocked)

        void BuildThermoHand(Transform npc)
        {
            _thermoHand = Ui.Rect(npc, "ThermoHand", 0.5f, 0.5f, 0.5f, 0.5f);
            _thermoHand.pivot = new Vector2(1f, 1f - ThermoMuzzleY / ThermoArtH);
            _thermoHand.sizeDelta = new Vector2(ThermoWidth, ThermoWidth * ThermoArtH / ThermoArtW);
            _thermoHandPic = _thermoHand.gameObject.AddComponent<Image>();
            _thermoHandPic.raycastTarget = false;
            // C266: 말풍선 바로 뒤 층. 나오고 돌아갈 때 말풍선 뒤로 지나가 글자를 가리지 않음 (인물 창 · 벽시계보다는 앞)
            _thermoHand.SetSiblingIndex(_bubble.transform.GetSiblingIndex());
            // 어두운 덮개: 화면 칸 (thermo_* 573×655 중 x 81~251 · y 74~198) 테두리 안쪽까지 조금 넉넉히
            Vector4 o = new(78f / ThermoArtW, 1f - 201f / ThermoArtH, 254f / ThermoArtW, 1f - 71f / ThermoArtH);
            _thermoHandOff = Ui.Box(_thermoHand, "ScreenOff", o.x, o.y, o.z, o.w, new Color(0.13f, 0.14f, 0.13f));
            _thermoHandOff.raycastTarget = false;
            _thermoHandLcd = ThermoLcd(_thermoHand, 24);
            _thermoHand.gameObject.SetActive(false);
        }

        // C266: 온도계 숫자. 자리 = 색 3종 그림에서 모두 색이 칠해진 칸 (화면이 기울어진 사각형이라 테두리보다 좁음, x 98~234 · y 92~184).
        //   글자 크기는 네 글자(40.3)가 그 폭에 들어가는 값으로 고정 (글자 폭 = 크기의 2배)
        static Text ThermoLcd(Transform pic, int px)
        {
            var t = Ui.Label(pic, "Lcd", 98f / ThermoArtW, 1f - 184f / ThermoArtH, 234f / ThermoArtW, 1f - 92f / ThermoArtH, "", px, new Color(0.08f, 0.08f, 0.07f), TextAnchor.MiddleCenter);
            t.fontSize = px;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            return t;
        }

        // 화면이 켜짐: 결과 색 그림 + 숫자. 꺼짐: 어두운 화면 (색 · 숫자 없음)
        void SetThermoScreen(bool on)
        {
            _thermoHandPic.sprite = Ui.Art(on ? ThermoArtName : "thermo_normal");
            _thermoHandOff.gameObject.SetActive(!on);
            _thermoHandLcd.text = on ? ThermoNumber : "";
        }

        // 이마 옆 자리 (월드 좌표): 화면에서 왼쪽 머리 옆선. 초상마다 머리 자리 · 크기 · 좌우 반전이 달라 서 있는 자리 기준으로 셈 (FaceView.HeadSide)
        Vector3 ThermoAim()
        {
            float k = _npc.lossyScale.x;
            var img = FaceView.LastTopImage;
            var holder = FaceView.LastTop;
            if (img == null || holder == null) // 초상 그림이 없을 때 (도형 얼굴)
                return _boothFace.TransformPoint(Rect.NormalizedToPoint(_boothFace.rect, new Vector2(0.22f, 0.65f)));
            var rt = img.rectTransform;
            Vector3 s = FaceView.LastTopScale;
            var (left, right, row) = FaceView.HeadSide(V.Face.Portrait);
            float side = s.x < 0f ? right : left;
            Vector3 p = rt.localPosition + new Vector3((side - rt.pivot.x) * rt.rect.width * s.x, -row * rt.rect.height * s.y, 0f);
            Vector3 walk = holder.parent.TransformVector(holder.anchoredPosition); // 걸어 들어오는 중이면 선 자리로 되돌려 셈
            return holder.TransformPoint(p) - walk - new Vector3(ThermoGap * k, 0f, 0f);
        }

        // 상자에서 나오는 자리: 테이블 위 상자 가운데에 온도계 가운데가 오게
        Vector3 ThermoHome()
        {
            var r = (RectTransform)_boxBtn.transform;
            Vector2 half = (_thermoHand.pivot - new Vector2(0.5f, 0.5f)) * _thermoHand.rect.size * ThermoStartScale * _npc.lossyScale.x;
            return r.TransformPoint(r.rect.center) + Quaternion.Euler(0f, 0f, ThermoStartTilt) * half;
        }

        // u: 0 = 상자 · 1 = 이마 옆
        void PlaceThermo(float u)
        {
            _thermoHand.position = Vector3.Lerp(ThermoHome(), ThermoAim(), u);
            float s = Mathf.Lerp(ThermoStartScale, 1f, u);
            _thermoHand.localScale = new Vector3(s, s, 1f);
            _thermoHand.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(ThermoStartTilt, 0f, u));
        }

        void StartThermo()
        {
            StopThermo();
            _thermoUsed = true;
            CloseToolBox();
            _inspectLine.text = "";
            LineKind(0);
            SetThermoScreen(false);
            PlaceThermo(0f);
            _thermoHand.gameObject.SetActive(true);
            foreach (var g in _talkGroups) if (g != null) g.blocksRaycasts = false; // 서류 · 단말기 · 판정 칸: 색은 그대로, 클릭만 막음
            _thermoT0 = Time.time;
            _thermoCo = StartCoroutine(ThermoMotion());
        }

        IEnumerator ThermoMotion()
        {
            for (float t = 0f; t < ThermoGoTime; t += Time.deltaTime)
            {
                PlaceThermo(Mathf.SmoothStep(0f, 1f, t / ThermoGoTime));
                yield return null;
            }
            for (float t = 0f; t < ThermoHoldTime || _entering; t += Time.deltaTime) // 방문자가 걸어 들어오는 중이면 설 때까지 기다림
            {
                PlaceThermo(1f);
                yield return null;
            }
            SetThermoScreen(true);
            ThermoResultShown();
            for (float t = 0f; t < ThermoShowTime; t += Time.deltaTime)
            {
                PlaceThermo(1f);
                yield return null;
            }
            for (float t = 0f; t < ThermoBackTime; t += Time.deltaTime)
            {
                PlaceThermo(1f - Mathf.SmoothStep(0f, 1f, t / ThermoBackTime));
                yield return null;
            }
            StopThermo();
        }

        // 끝남 · 끊김 (방문자 바뀜 · 하루 끝 · 메뉴 · 불러오기): 온도계를 치우고 잠금을 풂
        void StopThermo()
        {
            if (_thermoCo == null) return;
            StopCoroutine(_thermoCo);
            _thermoCo = null;
            _thermoHand.gameObject.SetActive(false);
            foreach (var g in _talkGroups) if (g != null) g.blocksRaycasts = true;
        }
    }
}
