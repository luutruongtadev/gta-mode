using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GtaMods.Shared;

namespace QuickMask
{
    /// <summary>
    /// Mặt nạ & phụ kiện:
    ///  - [O] bấm nhanh: đeo / tháo mặt nạ (có động tác). [Shift + O] đổi mặt nạ khác.
    ///  - [giữ O]: vòng phụ kiện kiểu vòng đổi súng: mặt nạ, mũ, kính, khuyên tai, đồng hồ, vòng tay, túi (mod Backpack), chỉnh vị trí mặt nạ.
    ///  - Mặt nạ ĐEO THẬT trên đầu: Michael / Franklin / Trevor không có mặt nạ trong bộ quần áo, nên mod gắn mặt nạ vật thể
    ///    lên xương đầu. Nhân vật khác (có mặt nạ trong bộ quần áo) dùng mặt nạ quần áo.
    ///  - Chỉnh vị trí mặt nạ ngay trong game (vòng phụ kiện -> "Chinh vi tri"), lưu vào QuickMask.data.ini.
    ///  - Kết hợp RealisticWanted: đeo mặt nạ -> nhân chứng / camera không thấy mặt. Cảnh sát đứng gần sẽ yêu cầu tháo.
    /// </summary>
    public class Main : Script
    {
        private const int MaskComponent = 1, HeadBone = 31086;

        private sealed class MaskDef
        {
            public string Name, Model;
            public float X, Y, Z, RX, RY, RZ;
        }

        // Mặt nạ vật thể có sẵn trong game. Vị trí gắn là ước lượng - chỉnh trong game rồi lưu.
        private readonly MaskDef[] _masks =
        {
            new MaskDef { Name = "Mat na dac nhiem", Model = "prop_mask_specops", X = 0.02f, Y = 0.05f, Z = 0f, RX = 0f, RY = -90f, RZ = 180f },
            new MaskDef { Name = "Mat na chong dan", Model = "prop_mask_ballistic", X = 0.02f, Y = 0.05f, Z = 0f, RX = 0f, RY = -90f, RZ = 180f },
            new MaskDef { Name = "Mat na cuu hoa", Model = "prop_mask_fireman", X = 0.02f, Y = 0.05f, Z = 0f, RX = 0f, RY = -90f, RZ = 180f },
            new MaskDef { Name = "Mat na motocross", Model = "prop_mask_motox", X = 0.02f, Y = 0.05f, Z = 0f, RX = 0f, RY = -90f, RZ = 180f },
            new MaskDef { Name = "Mat na Bugstar", Model = "prop_mask_bugstar", X = 0.02f, Y = 0.05f, Z = 0f, RX = 0f, RY = -90f, RZ = 180f },
        };

        private static readonly (int Anchor, string Name, string Icon)[] Accessories =
        {
            (0, "Mu / non", "Mu"), (1, "Kinh", "Ki"), (2, "Khuyen tai", "Kt"), (6, "Dong ho", "DH"), (7, "Vong tay", "VT"),
        };

        private readonly Keys _key;
        private readonly bool _copsSuspicious;
        private readonly int _warnSeconds;
        private readonly string _mode;
        private readonly ScriptSettings _data;
        private readonly RadialMenu _wheel = new RadialMenu { Title = "PHU KIEN", Accent = Color.FromArgb(255, 120, 200, 255) };

        private string _character;
        private int _favDrawable, _favTexture, _maskIndex;
        private Prop _maskProp;
        private int _nextCheck, _warnedAt, _copCooldownUntil, _keyDownAt = -1;
        private Ped _warningCop;
        private readonly int[] _savedDrawable = new int[8], _savedTexture = new int[8];

        // Chỉnh vị trí mặt nạ
        private bool _tuning;
        private MaskDef _tuneBackup;

        public Main()
        {
            _key = Settings.GetValue("Keys", "ToggleMask", Keys.O);
            _copsSuspicious = Settings.GetValue("Police", "CopsSuspicious", true);
            _warnSeconds = Settings.GetValue("Police", "SecondsToComply", 6);
            _mode = Settings.GetValue("Mask", "Mode", "Auto");
            _data = ScriptSettings.Load(Path.Combine(BaseDirectory, "QuickMask.data.ini"));
            for (int i = 0; i < _masks.Length; i++) LoadMaskPlacement(i);
            for (int i = 0; i < 8; i++) _savedDrawable[i] = -1;

            _wheel.Confirmed = OnWheel;
            Tick += Perf.Wrap(this, "QuickMask", OnTick);
            KeyDown += Perf.WrapKey(GetType().Namespace, OnKeyDown);
            KeyUp += Perf.WrapKey(GetType().Namespace, OnKeyUp);
            Aborted += (s, e) => { _wheel.Close(false); RemoveMaskProp(); ModBus.SetFlag("MaskWorn", false); };
        }

        // ------------------------------------------------------------------ dữ liệu

        private static string CharacterKey(Ped p)
        {
            int h = p.Model.Hash;
            if (h == Game.GenerateHash("player_zero")) return "Michael";
            if (h == Game.GenerateHash("player_one")) return "Franklin";
            if (h == Game.GenerateHash("player_two")) return "Trevor";
            return "Other";
        }

        private void EnsureCharacter(Ped player)
        {
            string who = CharacterKey(player);
            if (who == _character) return;
            _character = who;
            RemoveMaskProp();
            _favDrawable = _data.GetValue(who, "Drawable", 0);
            _favTexture = _data.GetValue(who, "Texture", 0);
            _maskIndex = Math.Max(0, Math.Min(_masks.Length - 1, _data.GetValue(who, "ObjectMask", 0)));
            for (int a = 0; a < 8; a++)
            {
                string v = _data.GetValue(who, "Prop" + a, "");
                string[] p = v.Split(',');
                _savedDrawable[a] = p.Length == 2 && int.TryParse(p[0], out int d) ? d : -1;
                _savedTexture[a] = p.Length == 2 && int.TryParse(p[1], out int t) ? t : 0;
            }
        }

        private void SaveCharacter()
        {
            _data.SetValue(_character, "Drawable", _favDrawable);
            _data.SetValue(_character, "Texture", _favTexture);
            _data.SetValue(_character, "ObjectMask", _maskIndex);
            for (int a = 0; a < 8; a++)
                if (_savedDrawable[a] >= 0) _data.SetValue(_character, "Prop" + a, $"{_savedDrawable[a]},{_savedTexture[a]}");
            _data.Save();
        }

        private void LoadMaskPlacement(int i)
        {
            MaskDef m = _masks[i];
            string v = _data.GetValue("Placement", m.Model, "");
            string[] p = v.Split(',');
            if (p.Length != 6) return;
            float[] f = new float[6];
            for (int k = 0; k < 6; k++) if (!float.TryParse(p[k], NumberStyles.Float, CultureInfo.InvariantCulture, out f[k])) return;
            m.X = f[0]; m.Y = f[1]; m.Z = f[2]; m.RX = f[3]; m.RY = f[4]; m.RZ = f[5];
        }

        private void SaveMaskPlacement(MaskDef m)
        {
            _data.SetValue("Placement", m.Model, string.Format(CultureInfo.InvariantCulture, "{0:0.###},{1:0.###},{2:0.###},{3:0.#},{4:0.#},{5:0.#}", m.X, m.Y, m.Z, m.RX, m.RY, m.RZ));
            _data.Save();
        }

        // ------------------------------------------------------------------ mặt nạ

        /// <summary>Nhân vật dùng mặt nạ vật thể (nhân vật cốt truyện) hay mặt nạ quần áo.</summary>
        private bool UseObjectMask(Ped p)
        {
            if (_mode.Equals("Object", StringComparison.OrdinalIgnoreCase)) return true;
            if (_mode.Equals("Clothing", StringComparison.OrdinalIgnoreCase)) return false;
            return CharacterKey(p) != "Other" || Function.Call<int>(Hash.GET_NUMBER_OF_PED_DRAWABLE_VARIATIONS, p, MaskComponent) <= 1;
        }

        private bool MaskOn(Ped p) => (_maskProp != null && _maskProp.Exists()) || Function.Call<int>(Hash.GET_PED_DRAWABLE_VARIATION, p, MaskComponent) > 0;

        private static bool IsValid(Ped p, int drawable, int texture) =>
            Function.Call<bool>(Hash.IS_PED_COMPONENT_VARIATION_VALID, p, MaskComponent, drawable, texture);

        private static int NextClothingMask(Ped p, int after)
        {
            int count = Function.Call<int>(Hash.GET_NUMBER_OF_PED_DRAWABLE_VARIATIONS, p, MaskComponent);
            for (int i = 1; i <= count; i++)
            {
                int d = (after + i) % Math.Max(1, count);
                if (d != 0 && IsValid(p, d, 0)) return d;
            }
            return 0;
        }

        private void PutOn(Ped p)
        {
            PlayMaskAnim(p);
            if (UseObjectMask(p))
            {
                if (!AttachMask(p, _masks[_maskIndex]))
                {
                    // Model không có: thử các mặt nạ khác
                    for (int i = 1; i < _masks.Length && (_maskProp == null || !_maskProp.Exists()); i++)
                    {
                        int k = (_maskIndex + i) % _masks.Length;
                        if (AttachMask(p, _masks[k])) _maskIndex = k;
                    }
                }
                if (_maskProp == null) { Notification.Show("~r~Khong tai duoc mat na nao."); return; }
            }
            else
            {
                int d = _favDrawable, t = _favTexture;
                if (d <= 0 || !IsValid(p, d, t)) { d = NextClothingMask(p, 0); t = 0; }
                if (d == 0) { Notification.Show("~r~Nhan vat nay khong co mat na."); return; }
                Function.Call(Hash.SET_PED_COMPONENT_VARIATION, p, MaskComponent, d, t, 0);
                _favDrawable = d; _favTexture = t;
            }
            ModBus.SetFlag("MaskWorn", true);
            SaveCharacter();
            Notification.Show(ModBus.RealisticWantedInstalled ? "Da deo mat na. ~g~Nhan chung se khong ta duoc mat ban." : "Da deo mat na.");
        }

        private void TakeOff(Ped p)
        {
            PlayMaskAnim(p);
            RemoveMaskProp();
            if (Function.Call<int>(Hash.GET_PED_DRAWABLE_VARIATION, p, MaskComponent) > 0)
                Function.Call(Hash.SET_PED_COMPONENT_VARIATION, p, MaskComponent, 0, 0, 0);
            ModBus.SetFlag("MaskWorn", false);
            Notification.Show("Da thao mat na.");
        }

        private void NextMask(Ped p)
        {
            if (UseObjectMask(p))
            {
                _maskIndex = (_maskIndex + 1) % _masks.Length;
                if (MaskOn(p)) { PlayMaskAnim(p); RemoveMaskProp(); AttachMask(p, _masks[_maskIndex]); }
                Notification.Show($"Mat na: {_masks[_maskIndex].Name}");
            }
            else
            {
                int next = NextClothingMask(p, Math.Max(0, Function.Call<int>(Hash.GET_PED_DRAWABLE_VARIATION, p, MaskComponent)));
                if (next == 0) { Notification.Show("~r~Nhan vat nay khong co mat na."); return; }
                PlayMaskAnim(p);
                Function.Call(Hash.SET_PED_COMPONENT_VARIATION, p, MaskComponent, next, 0, 0);
                _favDrawable = next; _favTexture = 0;
                ModBus.SetFlag("MaskWorn", true);
            }
            SaveCharacter();
        }

        private bool AttachMask(Ped p, MaskDef m)
        {
            RemoveMaskProp();
            Prop prop = ModUtil.SpawnProp(m.Model, p.Position + new Vector3(0, 0, 1.5f));
            if (prop == null) return false;
            prop.IsCollisionEnabled = false;
            _maskProp = prop;
            PlaceMask(p, m);
            return true;
        }

        private void PlaceMask(Ped p, MaskDef m)
        {
            if (_maskProp == null || !_maskProp.Exists()) return;
            Function.Call(Hash.DETACH_ENTITY, _maskProp, false, false);
            Function.Call(Hash.ATTACH_ENTITY_TO_ENTITY, _maskProp, p, Function.Call<int>(Hash.GET_PED_BONE_INDEX, p, HeadBone),
                m.X, m.Y, m.Z, m.RX, m.RY, m.RZ, true, true, false, true, 1, true);
        }

        private void RemoveMaskProp()
        {
            if (_maskProp != null && _maskProp.Exists()) _maskProp.Delete();
            _maskProp = null;
        }

        private void PlayMaskAnim(Ped player)
        {
            string dict = player.IsInVehicle() ? "mp_masks@standard_car@ds@" : "mp_masks@on_foot";
            if (!ModUtil.RequestAnimDict(dict)) return;
            player.Task.PlayAnimation(dict, "put_on_mask", 8f, 900, AnimationFlags.UpperBodyOnly | AnimationFlags.Secondary);
            Wait(550); // đổi mặt nạ đúng lúc tay đưa lên mặt
        }

        // ------------------------------------------------------------------ phụ kiện (mũ, kính, đồng hồ...)

        private bool HasProp(Ped p, int anchor) => Function.Call<int>(Hash.GET_PED_PROP_INDEX, p, anchor) >= 0;

        private void ToggleAccessory(Ped p, int anchor, string name)
        {
            PlayMaskAnim(p);
            if (HasProp(p, anchor))
            {
                _savedDrawable[anchor] = Function.Call<int>(Hash.GET_PED_PROP_INDEX, p, anchor);
                _savedTexture[anchor] = Function.Call<int>(Hash.GET_PED_PROP_TEXTURE_INDEX, p, anchor);
                Function.Call(Hash.CLEAR_PED_PROP, p, anchor);
                Notification.Show($"Da thao {name.ToLowerInvariant()}.");
            }
            else if (_savedDrawable[anchor] >= 0)
            {
                Function.Call(Hash.SET_PED_PROP_INDEX, p, anchor, _savedDrawable[anchor], _savedTexture[anchor], true);
                Notification.Show($"Da deo {name.ToLowerInvariant()}.");
            }
            SaveCharacter();
        }

        // ------------------------------------------------------------------ vòng phụ kiện

        private void OpenWheel(Ped p)
        {
            _wheel.Items.Clear();
            bool objMask = UseObjectMask(p), on = MaskOn(p);
            _wheel.Footer = "Chuot / mui ten: chon   -   Tha phim " + _key + ": chon";
            _wheel.Items.Add(new RadialItem { Title = on ? "Thao mat na" : "Deo mat na", Sub = objMask ? _masks[_maskIndex].Name : "Mat na trong bo quan ao", Icon = "MN", Tag = "mask", Color = Color.FromArgb(255, 60, 60, 70) });
            _wheel.Items.Add(new RadialItem { Title = "Doi mat na", Sub = objMask ? $"Tiep: {_masks[(_maskIndex + 1) % _masks.Length].Name}" : "Mat na khac", Icon = ">>", Tag = "next", Color = Color.FromArgb(255, 60, 60, 70) });
            foreach (var (anchor, name, icon) in Accessories)
            {
                bool has = HasProp(p, anchor), saved = _savedDrawable[anchor] >= 0;
                _wheel.Items.Add(new RadialItem
                {
                    Title = has ? $"Thao {name.ToLowerInvariant()}" : $"Deo {name.ToLowerInvariant()}",
                    Sub = has ? "Dang deo" : saved ? "Da thao - chon de deo lai" : "Nhan vat dang khong co (mua o tiem quan ao)",
                    Icon = icon, Tag = anchor, Enabled = has || saved, Color = Color.FromArgb(255, 50, 80, 110),
                });
            }
            if (ModBus.HasAction("Backpack.Toggle"))
                _wheel.Items.Add(new RadialItem { Title = "Deo / thao tui", Sub = "Tui deo (mod Backpack)", Icon = "Tu", Tag = "bag", Color = Color.FromArgb(255, 150, 90, 20) });
            if (objMask)
                _wheel.Items.Add(new RadialItem { Title = "Chinh vi tri mat na", Sub = "Neu mat na lech / xuyen dau: chinh bang phim, Enter de luu", Icon = "+", Tag = "tune", Color = Color.FromArgb(255, 90, 90, 100) });
            _wheel.Open();
        }

        private void OnWheel(RadialItem it)
        {
            Ped p = ModUtil.PlayerPed;
            switch (it.Tag)
            {
                case "mask": if (MaskOn(p)) TakeOff(p); else PutOn(p); break;
                case "next": NextMask(p); break;
                case "bag": ModBus.InvokeAction("Backpack.Toggle"); break;
                case "tune": StartTuning(p); break;
                case int anchor:
                    foreach (var a in Accessories) if (a.Anchor == anchor) ToggleAccessory(p, anchor, a.Name);
                    break;
            }
        }

        // ------------------------------------------------------------------ chỉnh vị trí mặt nạ

        private void StartTuning(Ped p)
        {
            if (!MaskOn(p) || _maskProp == null) PutOn(p);
            if (_maskProp == null) return;
            MaskDef m = _masks[_maskIndex];
            _tuneBackup = new MaskDef { X = m.X, Y = m.Y, Z = m.Z, RX = m.RX, RY = m.RY, RZ = m.RZ };
            _tuning = true;
        }

        private void TuneKey(Keys k, bool shift)
        {
            MaskDef m = _masks[_maskIndex];
            float step = shift ? 0.02f : 0.005f, rot = shift ? 10f : 2f;
            switch (k)
            {
                case Keys.Left: m.X -= step; break;
                case Keys.Right: m.X += step; break;
                case Keys.Up: m.Y += step; break;
                case Keys.Down: m.Y -= step; break;
                case Keys.PageUp: m.Z += step; break;
                case Keys.PageDown: m.Z -= step; break;
                case Keys.NumPad4: m.RZ -= rot; break;
                case Keys.NumPad6: m.RZ += rot; break;
                case Keys.NumPad8: m.RY += rot; break;
                case Keys.NumPad2: m.RY -= rot; break;
                case Keys.NumPad7: m.RX -= rot; break;
                case Keys.NumPad9: m.RX += rot; break;
                case Keys.Return:
                    _tuning = false;
                    SaveMaskPlacement(m);
                    Notification.Show($"~g~Da luu vi tri {m.Name}.");
                    return;
                case Keys.Back:
                    _tuning = false;
                    m.X = _tuneBackup.X; m.Y = _tuneBackup.Y; m.Z = _tuneBackup.Z; m.RX = _tuneBackup.RX; m.RY = _tuneBackup.RY; m.RZ = _tuneBackup.RZ;
                    break;
                default: return;
            }
            PlaceMask(ModUtil.PlayerPed, m);
        }

        // ------------------------------------------------------------------ phím & vòng lặp

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            Ped player = ModUtil.PlayerPed;
            if (_tuning) { TuneKey(e.KeyCode, e.Shift); return; }
            if (_wheel.Visible)
            {
                if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Up) _wheel.Step(-1);
                else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Down) _wheel.Step(1);
                return;
            }
            if (e.KeyCode != _key || player.IsDead || player.IsRagdoll || player.IsSwimming) return;
            EnsureCharacter(player);
            if (e.Shift) { NextMask(player); return; }
            if (_keyDownAt < 0) _keyDownAt = Game.GameTime; // giữ phím -> vòng phụ kiện (xem OnTick)
        }

        private void OnKeyUp(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != _key) return;
            if (_wheel.Visible) { _wheel.Close(true); _keyDownAt = -1; return; }
            if (_keyDownAt >= 0 && !e.Shift)
            {
                _keyDownAt = -1;
                Ped p = ModUtil.PlayerPed;
                if (MaskOn(p)) TakeOff(p); else PutOn(p); // bấm nhanh: đeo / tháo
            }
            _keyDownAt = -1;
        }

        private void OnTick(object sender, EventArgs e)
        {
            Ped player = ModUtil.PlayerPed;
            if (_keyDownAt >= 0 && !_wheel.Visible && Game.GameTime - _keyDownAt > 300) { EnsureCharacter(player); OpenWheel(player); }
            if (_wheel.Visible) { if (player.IsDead) _wheel.Close(false); else _wheel.Draw(); }
            if (_tuning) DrawTuning();

            if (Game.GameTime < _nextCheck) return;
            _nextCheck = Game.GameTime + 500;
            if (player.IsDead) { _warningCop = null; RemoveMaskProp(); ModBus.SetFlag("MaskWorn", false); return; }
            EnsureCharacter(player);

            // Mặt nạ vật thể bị mất (đổi nhân vật, chết...) -> tắt cờ
            if (_maskProp != null && (!_maskProp.Exists() || !_maskProp.IsAttachedTo(player))) RemoveMaskProp();
            int comp = Function.Call<int>(Hash.GET_PED_DRAWABLE_VARIATION, player, MaskComponent);
            ModBus.SetFlag("MaskWorn", (_maskProp != null) || comp > 0);

            // Mặt nạ quần áo mua ở cửa hàng -> nhớ làm yêu thích
            if (comp > 0 && (comp != _favDrawable || Function.Call<int>(Hash.GET_PED_TEXTURE_VARIATION, player, MaskComponent) != _favTexture))
            {
                _favDrawable = comp;
                _favTexture = Function.Call<int>(Hash.GET_PED_TEXTURE_VARIATION, player, MaskComponent);
                SaveCharacter();
            }

            if (_copsSuspicious) CheckCops(player, MaskOn(player));
        }

        private void DrawTuning()
        {
            MaskDef m = _masks[_maskIndex];
            ModUtil.HelpText($"Chinh {m.Name}: mui ten = X/Y, PgUp/PgDn = Z, NumPad 4/6 8/2 7/9 = xoay, Shift = buoc lon. Enter: luu, Backspace: huy.~n~" +
                             string.Format(CultureInfo.InvariantCulture, "X {0:0.###} Y {1:0.###} Z {2:0.###} | {3:0} {4:0} {5:0}", m.X, m.Y, m.Z, m.RX, m.RY, m.RZ));
            Game.DisableControlThisFrame(GTA.Control.MoveUpDown);
            Game.DisableControlThisFrame(GTA.Control.MoveLeftRight);
        }

        private void CheckCops(Ped player, bool masked)
        {
            if (!masked || Game.Player.WantedLevel > 0 || ModUtil.IsOnMission())
            {
                if (_warningCop != null && !masked) Notification.Show("~g~Canh sat: \"Tot. Di di.\"");
                _warningCop = null;
                return;
            }

            if (_warningCop == null)
            {
                if (Game.GameTime < _copCooldownUntil) return;
                foreach (Ped cop in World.GetNearbyPeds(player, 15f))
                {
                    if (!ModUtil.IsAlive(cop) || !ModUtil.IsCop(cop) || !ModUtil.CanSee(cop, player)) continue;
                    _warningCop = cop;
                    _warnedAt = Game.GameTime;
                    ModUtil.Speak(cop, "GENERIC_INSULT_MED");
                    Notification.Show($"~b~Canh sat:~s~ \"Nay! Thao mat na ra!\"~n~Bam ~b~{_key}~s~ trong {_warnSeconds} giay.");
                    return;
                }
                return;
            }

            bool copStillHere = ModUtil.IsAlive(_warningCop) && _warningCop.Position.DistanceTo(player.Position) < 30f;
            if (!copStillHere) { _warningCop = null; return; }

            if (Game.GameTime - _warnedAt > _warnSeconds * 1000)
            {
                _warningCop = null;
                _copCooldownUntil = Game.GameTime + 60_000;
                ModBus.ReportCrime("Deo mat na, chong lenh canh sat", 1, player.Position, true);
            }
        }
    }
}
