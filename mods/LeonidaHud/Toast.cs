using System;
using System.Drawing;
using GtaMods.Shared;

namespace LeonidaHud
{
    /// <summary>
    /// Thông báo giao dịch BuckUp kiểu GTA 6 (góc phải, dưới tiền): thẻ tối, chữ "BuckUp" xanh, số tiền lớn xanh / đỏ.
    /// Lấy giao dịch mới từ Economy qua ModBus (hỏi 4 lần / giây, chỉ đọc chuỗi khi có giao dịch mới).
    /// Không cài Economy thì không làm gì. Đang bật thì Economy không hiện thông báo thường cho giao dịch.
    /// </summary>
    public partial class Main
    {
        private const int ToastMs = 4000, MaxToasts = 3;
        private static readonly Color BuckGreen = Color.FromArgb(255, 29, 185, 84), BuckRed = Color.FromArgb(255, 235, 80, 90);

        private struct Toast { public int Start, Amount; public string Label, Money; }

        private readonly Toast[] _toasts = new Toast[MaxToasts]; // [0] = mới nhất
        private int _toastCount, _buckSeq = -1, _nextBuckPoll;

        private void SetBuckFlag() => ModBus.SetFlag("LeonidaHud.BuckToast", _modBuck && _visible);

        /// <summary>Gọi mỗi frame kể cả khi HUD ẩn, để không dồn thông báo cũ.</summary>
        private void PollBuckUp()
        {
            if (!_modBuck || _now < _nextBuckPoll) return;
            _nextBuckPoll = _now + 250;
            int seq = ModBus.CallFunc("BuckUp.TxSeq", -1);
            if (seq < 0 || seq == _buckSeq) return;
            bool first = _buckSeq < 0;
            _buckSeq = seq;
            if (first) return; // lần đầu chỉ ghi nhận, không hiện giao dịch cũ
            if (!HudRules.ParseTx(ModBus.CallFunc("BuckUp.Tx", ""), out int amount, out string label)) return;
            for (int i = MaxToasts - 1; i > 0; i--) _toasts[i] = _toasts[i - 1];
            _toasts[0] = new Toast { Start = _now, Amount = amount, Label = label, Money = HudRules.Money(amount) };
            if (_toastCount < MaxToasts) _toastCount++;
        }

        private void DrawToasts()
        {
            if (_toastCount == 0) return;
            float w = Draw.W(0.27f), h = 0.05f, gap = 0.006f;
            float right = 1f - SafeMargin();
            float top = SafeMargin() + 0.13f;
            int shown = 0;
            for (int i = 0; i < _toastCount; i++)
            {
                Toast t = _toasts[i];
                int elapsed = _now - t.Start;
                int alpha = HudRules.ToastAlpha(elapsed, ToastMs);
                if (alpha <= 0) { if (i == _toastCount - 1) _toastCount--; continue; }
                float left = right - w + HudRules.ToastSlide(elapsed) * (w + Draw.W(0.02f));
                float y = top + shown * (h + gap);
                Draw.Box(left, y, w, h, Color.FromArgb(185 * alpha / 255, 10, 12, 16));
                Draw.Box(left, y, Draw.W(0.004f), h, Draw.Fade(BuckGreen, alpha));
                Draw.Text("BuckUp", left + Draw.W(0.014f), y + 0.004f, 0.3f, Draw.Fade(BuckGreen, alpha));
                Draw.Text(t.Label, left + Draw.W(0.014f), y + 0.024f, 0.32f, Draw.Fade(_text, alpha));
                Draw.Text(t.Money, left + w - Draw.W(0.012f), y + 0.008f, 0.55f, Draw.Fade(t.Amount > 0 ? BuckGreen : BuckRed, alpha), Draw.Align.Right);
                shown++;
            }
        }
    }
}
