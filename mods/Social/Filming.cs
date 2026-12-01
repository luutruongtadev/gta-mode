using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GtaMods.Core;
using GtaMods.Shared;

namespace Social
{
    /// <summary>
    /// NPC quay clip ngay ngoài đường (kiểu GTA 6):
    ///  - Có vụ ồn ào gần bạn (cướp, truy đuổi, tai nạn, pha bay xe...): tối đa 3 người đi đường đứng lại,
    ///    giơ điện thoại quay về phía bạn (dấu REC đỏ trên đầu họ, Focus thấy "DANG QUAY CLIP").
    ///  - Quay xong (~12-16 giây) họ đăng lên MXH; càng nhiều người quay (nhiều góc) clip càng lan nhanh.
    ///  - Chĩa súng vào người đang quay: họ hoảng, xóa clip rồi bỏ chạy. Ai cũng bị dọa thì không có clip.
    /// Mượn NPC có sẵn (không tạo mới), không đụng NPC nhiệm vụ / NPC do mod khác giữ.
    /// </summary>
    public partial class Main
    {
        private sealed class PendingClip
        {
            public string Kind, Text;
            public int Intensity, UploadAt, Uploaded, Deleted, Active;
            public Vector3 Pos;
            public bool Face;
        }

        private sealed class Filmer
        {
            public Ped Ped;
            public PendingClip Clip;
        }

        private const string FilmScenario = "WORLD_HUMAN_MOBILE_FILM_SHOCKING";
        private readonly List<Filmer> _filmers = new List<Filmer>();
        private readonly List<PendingClip> _pending = new List<PendingClip>();
        private readonly List<FocusHint> _hints = new List<FocusHint>();
        private int _nextFilmLogic;
        private bool _hintsPublished;

        private bool IsFilming(Ped p)
        {
            foreach (Filmer f in _filmers) if (f.Ped == p) return true;
            return false;
        }

        /// <summary>Có thể mượn NPC này không: dân thường đi bộ, còn sống, không phải NPC nhiệm vụ / mod khác giữ.</summary>
        private bool Borrowable(Ped p, Ped player, float minDist, float maxDist)
        {
            if (p == null || !p.Exists() || p.IsDead || p == player || !p.IsHuman || p.IsInVehicle() || p.IsPersistent) return false;
            if (ModUtil.IsCop(p) || p.IsInCombat || p.IsFleeing || p.IsRagdoll || p.IsSwimming || IsFilming(p) || (_fan != null && _fan == p)) return false;
            float d = p.Position.DistanceTo(player.Position);
            return d >= minDist && d <= maxDist;
        }

        private bool StartFilming(string kind, string text, int intensity, Vector3 pos, bool face)
        {
            if (_pending.Count >= 2) return false;
            Ped player = Game.Player.Character;
            var clip = new PendingClip { Kind = kind, Text = text, Intensity = intensity, Pos = pos, Face = face, UploadAt = Game.GameTime + 12000 + _rng.Next(4000) };

            int want = Math.Min(_maxFilmers, Perf.CosmeticAllowed ? _maxFilmers : 1);
            foreach (Ped p in SharedScan.Peds(40f))
            {
                if (clip.Active >= want) break;
                if (!Borrowable(p, player, 5f, 40f)) continue;
                p.Task.ClearAll();
                p.BlockPermanentEvents = true;
                p.Task.StartScenario(FilmScenario, (player.Position - p.Position).ToHeading());
                if (_rng.Next(2) == 0) ModUtil.Speak(p, "GENERIC_SHOCKED_MED");
                _filmers.Add(new Filmer { Ped = p, Clip = clip });
                clip.Active++;
            }
            if (clip.Active == 0) return false; // không ai đứng gần -> đăng ngay như clip quay từ xa
            _pending.Add(clip);
            if (kind != "stunt")
                Screen.ShowSubtitle($"~y~{clip.Active} nguoi~s~ dang gio dien thoai quay ban. Chia sung vao ho de bat xoa clip.", 4000);
            return true;
        }

        private void UpdateFilming()
        {
            DrawFilmerMarks();
            if (!ModUtil.Every(ref _nextFilmLogic, 250)) return;

            Ped player = Game.Player.Character;
            int now = Game.GameTime;
            Entity aimed = PlayerArmed(player) ? Game.Player.TargetedEntity : null;

            for (int i = _filmers.Count - 1; i >= 0; i--)
            {
                Filmer f = _filmers[i];
                PendingClip c = f.Clip;
                if (!ModUtil.IsAlive(f.Ped)) { c.Active--; _filmers.RemoveAt(i); continue; }

                bool threatened = aimed != null && aimed.Handle == f.Ped.Handle && f.Ped.Position.DistanceTo(player.Position) < 35f;
                if (threatened)
                {
                    // Bị chĩa súng: xóa clip, giơ tay rồi chạy
                    c.Deleted++; c.Active--;
                    f.Ped.Task.ClearAll();
                    f.Ped.BlockPermanentEvents = false;
                    ModUtil.Speak(f.Ped, "GENERIC_FRIGHTENED_HIGH");
                    f.Ped.Task.ReactAndFlee(player);
                    Notification.Show("~o~Nguoi do da xoa clip~s~ va bo chay.");
                    _filmers.RemoveAt(i);
                    continue;
                }

                if (now >= c.UploadAt)
                {
                    c.Uploaded++; c.Active--;
                    f.Ped.Task.ClearAll();
                    f.Ped.BlockPermanentEvents = false;
                    f.Ped.Task.WanderAround();
                    _filmers.RemoveAt(i);
                    continue;
                }

                // Xoay theo bạn khi bạn di chuyển (giữ nguyên tư thế cầm máy)
                if (f.Ped.Position.DistanceTo(player.Position) < 60f)
                {
                    float want = (player.Position - f.Ped.Position).ToHeading();
                    float diff = Math.Abs(((want - f.Ped.Heading) % 360f + 540f) % 360f - 180f);
                    if (diff > 35f) f.Ped.Heading = want;
                }
            }

            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                PendingClip c = _pending[i];
                if (c.Active > 0 || now < c.UploadAt && c.Uploaded + c.Deleted == 0) continue;
                _pending.RemoveAt(i);
                if (c.Uploaded > 0)
                {
                    PostClip(c.Kind, c.Text, c.Intensity, c.Pos, c.Face, c.Uploaded);
                    ModBus.PhoneMessage("MXH", $"@{Handles[_rng.Next(Handles.Length)]} vua dang clip ban len MXH" + (c.Uploaded > 1 ? $" (cung {c.Uploaded - 1} nguoi khac)." : "."));
                }
                else if (c.Deleted > 0) Notification.Show("~g~Khong ai dang duoc clip~s~ - tat ca da xoa.");
            }

            PublishHints();
        }

        private static bool PlayerArmed(Ped p) => p.Weapons.Current != null && p.Weapons.Current.Hash != WeaponHash.Unarmed;

        /// <summary>Chấm đỏ + chữ REC trên đầu người đang quay (chỉ trong 40m).</summary>
        private void DrawFilmerMarks()
        {
            Vector3 me = Game.Player.Character.Position;
            bool blink = (Game.GameTime / 500) % 2 == 0;
            foreach (Filmer f in _filmers)
            {
                if (f.Ped == null || !f.Ped.Exists()) continue;
                Vector3 head = f.Ped.Position + new Vector3(0f, 0f, 1.15f);
                if (head.DistanceTo(me) > 40f) continue;
                if (blink)
                    Function.Call(Hash.DRAW_MARKER, 28, head.X, head.Y, head.Z, 0f, 0f, 0f, 0f, 0f, 0f, 0.07f, 0.07f, 0.07f, 230, 30, 30, 220, false, false, 2, false, 0, 0, false);
                Function.Call(Hash.SET_DRAW_ORIGIN, head.X, head.Y, head.Z + 0.12f, 0);
                Hud.Text("REC", 0f, 0f, 0.28f, 255, 60, 60, 230, Hud.Align.Center);
                Function.Call(Hash.CLEAR_DRAW_ORIGIN);
            }
        }

        /// <summary>Gợi ý cho mod Focus: ai đang quay, fan, người đang gọi cảnh sát.</summary>
        private void PublishHints()
        {
            _hints.Clear();
            foreach (Filmer f in _filmers)
                if (f.Ped != null && f.Ped.Exists()) _hints.Add(new FocusHint { Entity = f.Ped, Pos = f.Ped.Position, Label = "DANG QUAY CLIP", Kind = HintKind.Witness });
            if (_fan != null && _fan.Exists())
                _hints.Add(new FocusHint { Entity = _fan, Pos = _fan.Position, Label = _fanSnitch ? "DANG GOI 911" : "FAN", Kind = _fanSnitch ? HintKind.Witness : HintKind.Target });
            if (_hints.Count > 0) { FocusHints.Publish(ModName, _hints); _hintsPublished = true; }
            else if (_hintsPublished) { FocusHints.Clear(ModName); _hintsPublished = false; }
        }

        private void CleanupFilming()
        {
            foreach (Filmer f in _filmers)
                if (ModUtil.IsAlive(f.Ped)) { f.Ped.Task.ClearAll(); f.Ped.BlockPermanentEvents = false; }
            _filmers.Clear();
            _pending.Clear();
            FocusHints.Clear(ModName);
        }
    }
}
