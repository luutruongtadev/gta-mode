using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

namespace GtaMods.Shared
{
    /// <summary>
    /// Ô app của mod trên màn hình chính điện thoại iFruit GỐC (BuckUp, CarScan...), nhờ thư viện "iFruit Jailbreak" (sruckstar, cài riêng).
    ///
    /// - Gọi thư viện qua reflection: KHÔNG tham chiếu lúc build, không cài thư viện thì mod vẫn chạy bình thường (dùng cách mở cũ).
    /// - Thư viện ghi biến toàn cục của script điện thoại (bộ nhớ game, không phải file); chỉ hỗ trợ bản game có trong
    ///   cơ sở dữ liệu của nó (app trên màn hình chính: GTA V Legacy 1.73 / b3889). Bản khác: <c>appHome.Supported</c> = false → bỏ qua.
    /// - Màn hình app: danh sách cuộn vẽ bằng Scaleform của chính điện thoại (mỗi dòng 1 icon + 1 chuỗi).
    /// - Lỗi bất kỳ: gỡ ô app, tắt cầu nối, ghi log một lần.
    /// </summary>
    internal sealed class IFruitBridge
    {
        private delegate bool SelectFn(out int index);

        private readonly string _name, _module;
        private readonly string _iconName;
        private readonly Action _onOpen, _onBack;
        private readonly Action<int> _onSelect;

        private Type _homeType, _iconType;
        private object _app, _menu;
        private Action _update;
        private Func<bool> _justOpened, _justBack, _isOpen;
        private SelectFn _justSelected;
        private MethodInfo _clear, _addItem, _requestClose, _remove;
        private PropertyInfo _selectedIndex, _header, _itemEnabled;

        private int _tries, _nextTry;
        private bool _dead;

        public bool Active => _app != null && !_dead;
        public bool IsOpen => Active && SafeBool(_isOpen);

        public IFruitBridge(string module, string name, string iconName, Action onOpen, Action<int> onSelect, Action onBack)
        {
            _module = module;
            _name = name;
            _iconName = iconName;
            _onOpen = onOpen;
            _onSelect = onSelect;
            _onBack = onBack;
        }

        /// <summary>Gọi MỖI FRAME (thư viện yêu cầu Update mỗi frame để bắt lúc bấm ô app và vẽ màn hình).</summary>
        public void Tick(int now)
        {
            if (_dead) return;
            if (_app == null)
            {
                // Thư viện có thể nạp sau mod này: thử lại mỗi 5s, tối đa 6 lần (~30s)
                if (now < _nextTry) return;
                _nextTry = now + 5000;
                if (++_tries > 6) { _dead = true; return; }
                try { TryRegister(); }
                catch (Exception ex) { Fail("Khong dang ky duoc app: " + ex.Message); }
                return;
            }
            try
            {
                _update();
                if (_justOpened()) _onOpen();
                if (!_isOpen()) return;
                if (_justBack()) _onBack();
                if (_justSelected(out int row)) _onSelect(row);
            }
            catch (Exception ex) { Fail("Loi khi chay app: " + ex.Message); }
        }

        /// <summary>Vẽ lại toàn bộ dòng. <paramref name="enabled"/>[i] = false: dòng chỉ để đọc (không chọn được).</summary>
        public void SetRows(List<string> texts, List<bool> enabled, int selected, string header)
        {
            if (!Active) return;
            try
            {
                _clear.Invoke(_menu, null);
                var args = new object[2];
                for (int i = 0; i < texts.Count; i++)
                {
                    args[0] = texts[i];
                    args[1] = 0;
                    object item = _addItem.Invoke(_menu, args);
                    if (!enabled[i] && item != null && _itemEnabled != null) _itemEnabled.SetValue(item, false);
                }
                if (_header != null) _header.SetValue(_menu, header);
                if (_selectedIndex != null && texts.Count > 0) _selectedIndex.SetValue(_menu, Math.Max(0, Math.Min(selected, texts.Count - 1)));
            }
            catch (Exception ex) { Fail("Khong ve duoc app: " + ex.Message); }
        }

        public int SelectedIndex
        {
            get
            {
                try { return Active && _selectedIndex != null ? (int)_selectedIndex.GetValue(_menu) : 0; }
                catch { return 0; }
            }
        }

        public void Close()
        {
            if (!Active) return;
            try { _requestClose.Invoke(_app, null); }
            catch (Exception ex) { Fail("Khong dong duoc app: " + ex.Message); }
        }

        /// <summary>Gỡ ô app (Aborted): chỉ gỡ ô của mình, không đụng ô của mod khác dùng chung thư viện.</summary>
        public void Shutdown()
        {
            if (_app == null) return;
            try { _remove?.Invoke(null, new[] { _app }); }
            catch { /* đang tắt script, bỏ qua */ }
            _app = null;
            _menu = null;
        }

        // ------------------------------------------------------------------ nội bộ

        private void TryRegister()
        {
            Assembly asm = FindLibrary();
            if (asm == null) return; // chưa nạp / không cài → thử lại sau, hết lượt thì thôi
            _homeType = asm.GetType("iFruitJailbreak.appHome", false);
            _iconType = asm.GetType("iFruitJailbreak.PhoneIcon", false);
            if (_homeType == null) { Fail("Thu vien khong co appHome (ban qua cu?)"); return; }

            object supported = GetStatic(_homeType, "Supported");
            if (!(supported is bool ok) || !ok)
            {
                _dead = true;
                Log("Ban game nay chua duoc iFruit Jailbreak ho tro o man hinh chinh.");
                return;
            }

            MethodInfo register = FindMethod(_homeType, "RegisterApp", 2, BindingFlags.Static);
            MethodInfo update = FindMethod(_homeType, "Update", 0, BindingFlags.Static);
            _remove = FindMethod(_homeType, "Remove", 1, BindingFlags.Static);
            if (register == null || update == null) { Fail("Thu vien thieu RegisterApp / Update"); return; }

            object app = register.Invoke(null, FillArgs(register, _name, PickIcon()));
            if (app == null) { _dead = true; Log("Het cho tren man hinh chinh iFruit (toi da 6 app mod)."); return; }

            Type appType = app.GetType();
            object menu = appType.GetProperty("Menu")?.GetValue(app);
            if (menu == null) { Fail("App khong co Menu"); return; }
            Type menuType = menu.GetType();

            _update = (Action)Delegate.CreateDelegate(typeof(Action), update);
            _justOpened = BoolFn(app, appType, "JustOpened");
            _isOpen = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), app, appType.GetProperty("IsOpen").GetGetMethod());
            _requestClose = FindMethod(appType, "RequestClose", 0, BindingFlags.Instance);
            _justBack = BoolFn(menu, menuType, "JustBackedOut");
            MethodInfo sel = null;
            foreach (MethodInfo m in menuType.GetMethods())
            {
                ParameterInfo[] p = m.GetParameters();
                if (m.Name == "JustSelected" && p.Length == 1 && p[0].ParameterType.IsByRef) { sel = m; break; }
            }
            _justSelected = (SelectFn)Delegate.CreateDelegate(typeof(SelectFn), menu, sel);
            _clear = FindMethod(menuType, "Clear", 0, BindingFlags.Instance);
            _addItem = menuType.GetMethod("AddItem", new[] { typeof(string), typeof(int) });
            _selectedIndex = menuType.GetProperty("SelectedIndex");
            _header = menuType.GetProperty("Header");
            if (_addItem != null) _itemEnabled = _addItem.ReturnType.GetProperty("Enabled");
            // Tự xử lý nút Back: trang con → về trang chính BuckUp, trang chính → đóng app
            menuType.GetProperty("CloseOnBack")?.SetValue(menu, false);
            if (_requestClose == null || _clear == null || _addItem == null) { Fail("Thu vien thieu ham menu"); return; }

            _app = app;
            _menu = menu;
            Log("Da them app " + _name + " vao man hinh chinh iFruit.");
        }

        private static Assembly FindLibrary()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                if (a.GetType("iFruitJailbreak.appHome", false) != null) return a;
            // Chưa ai nạp: nhờ ScriptHookVDotNet tìm theo tên trong thư mục scripts (không tự dựng đường dẫn)
            foreach (string n in new[] { "iFruit Jailbreak", "iFruitJailbreak" })
            {
                try { return Assembly.Load(n); }
                catch { /* không có tên này */ }
            }
            return null;
        }

        /// <summary>Icon trong ini nếu nằm trong danh sách icon của màn hình chính, không thì icon đầu danh sách.</summary>
        private int PickIcon()
        {
            int wanted = _iconType != null && GetStatic(_iconType, _iconName) is int w ? w : -1;
            int first = -1;
            MethodInfo list = _iconType != null ? FindMethod(_iconType, "HomeScreenIconList", 0, BindingFlags.Static) : null;
            if (list != null && list.Invoke(null, null) is IEnumerable ids)
            {
                foreach (object o in ids)
                {
                    if (!(o is int id)) continue;
                    if (first < 0) first = id;
                    if (id == wanted) return id;
                }
            }
            return wanted > 0 && list == null ? wanted : (first > 0 ? first : 1);
        }

        private static object[] FillArgs(MethodInfo m, string name, int icon)
        {
            ParameterInfo[] p = m.GetParameters();
            var args = new object[p.Length];
            args[0] = name;
            args[1] = icon;
            for (int i = 2; i < p.Length; i++) args[i] = p[i].HasDefaultValue ? p[i].DefaultValue : Type.Missing;
            return args;
        }

        private static MethodInfo FindMethod(Type t, string name, int paramCount, BindingFlags kind)
        {
            foreach (MethodInfo m in t.GetMethods(BindingFlags.Public | kind))
                if (m.Name == name && m.GetParameters().Length == paramCount) return m;
            if (paramCount < 2) return null;
            // RegisterApp có tham số mặc định (position, page): chấp nhận hàm nhiều tham số hơn
            foreach (MethodInfo m in t.GetMethods(BindingFlags.Public | kind))
                if (m.Name == name && m.GetParameters().Length >= paramCount) return m;
            return null;
        }

        private static Func<bool> BoolFn(object target, Type t, string name)
        {
            MethodInfo m = FindMethod(t, name, 0, BindingFlags.Instance);
            return (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), target, m);
        }

        private static object GetStatic(Type t, string name)
        {
            const BindingFlags f = BindingFlags.Public | BindingFlags.Static;
            PropertyInfo p = t.GetProperty(name, f);
            if (p != null) return p.GetValue(null);
            FieldInfo fi = t.GetField(name, f);
            return fi?.GetValue(null);
        }

        private static bool SafeBool(Func<bool> f)
        {
            try { return f != null && f(); }
            catch { return false; }
        }

        private void Fail(string why)
        {
            Log(why + " -> tat o app iFruit.");
            Shutdown();
            _dead = true;
        }

        private void Log(string msg) => Perf.Log(_module, "[iFruit] " + msg);
    }
}
