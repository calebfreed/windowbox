// TaskbarHook.dll - loaded into explorer.exe (taskbar) and StartMenuExperienceHost.exe
// (Start menu) through the XAML diagnostics API, the same mechanism TranslucentTB and
// Windhawk use. It watches the XAML tree, finds the background elements and replaces
// their brushes based on settings in HKCU\Software\TaskbarStyler, re-applying whenever
// that key changes. In explorer.exe it also creates the named event
// Local\TaskbarStyler_Apply, which the tray app uses to tell that the hook is loaded.

#include <windows.h>
#include <unknwn.h>
#include <ocidl.h>
#include <oaidl.h>
#include <xamlOM.h>
#undef GetCurrentTime  // windows.h macro clashes with a C++/WinRT method name

#include <winrt/base.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Foundation.Collections.h>
#include <winrt/Windows.System.h>
#include <winrt/Windows.UI.h>
#include <winrt/Windows.UI.Core.h>
#include <winrt/Windows.UI.Xaml.h>
#include <winrt/Windows.UI.Xaml.Controls.h>
#include <winrt/Windows.UI.Xaml.Media.h>
#include <winrt/Windows.UI.Xaml.Shapes.h>

#include <algorithm>
#include <atomic>
#include <cwchar>
#include <functional>
#include <memory>
#include <mutex>
#include <set>
#include <string>
#include <string_view>
#include <thread>
#include <vector>

namespace wux = winrt::Windows::UI::Xaml;
using winrt::Windows::System::DispatcherQueue;

// {6D2F3A1E-9B4C-4E7A-A8D1-3C5F7E2B9A40} - must match Injector.cs
static constexpr CLSID CLSID_TaskbarStylerTap =
    {0x6d2f3a1e, 0x9b4c, 0x4e7a, {0xa8, 0xd1, 0x3c, 0x5f, 0x7e, 0x2b, 0x9a, 0x40}};

// ---------------------------------------------------------------- process

static std::wstring ProcessName() {
    wchar_t exe[MAX_PATH] = L"";
    GetModuleFileNameW(nullptr, exe, MAX_PATH);
    const wchar_t* name = wcsrchr(exe, L'\\');
    return name ? name + 1 : exe;
}

static bool IsStartMenuProcess() {
    static const bool value = _wcsicmp(ProcessName().c_str(), L"StartMenuExperienceHost.exe") == 0;
    return value;
}

// ---------------------------------------------------------------- logging

// %LOCALAPPDATA%\TaskbarStyler\logs is the one folder the tray app lets sandboxed
// processes (the Start menu) write to.
static void LogRaw(std::wstring const& text) {
    wchar_t base[MAX_PATH];
    DWORD n = GetEnvironmentVariableW(L"LOCALAPPDATA", base, MAX_PATH);
    if (n == 0 || n >= MAX_PATH) return;
    std::wstring path = std::wstring(base) + L"\\TaskbarStyler\\logs\\hook.log";
    HANDLE h = CreateFileW(path.c_str(), FILE_APPEND_DATA, FILE_SHARE_READ | FILE_SHARE_WRITE,
                           nullptr, OPEN_ALWAYS, 0, nullptr);
    if (h == INVALID_HANDLE_VALUE) return;
    LARGE_INTEGER size{};
    if (GetFileSizeEx(h, &size) && size.QuadPart > 4 * 1024 * 1024) {
        // Start over rather than grow forever. (FILE_APPEND_DATA can't truncate, so reopen.)
        CloseHandle(h);
        h = CreateFileW(path.c_str(), GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr,
                        TRUNCATE_EXISTING, 0, nullptr);
        if (h == INVALID_HANDLE_VALUE) return;
    }
    std::string u8 = winrt::to_string(text);
    DWORD written = 0;
    WriteFile(h, u8.data(), static_cast<DWORD>(u8.size()), &written, nullptr);
    CloseHandle(h);
}

static void Log(std::wstring const& msg) {
    LogRaw(L"[" + ProcessName() + L" " + std::to_wstring(GetCurrentProcessId()) + L"] " + msg + L"\r\n");
}

// ---------------------------------------------------------------- settings

struct Settings {
    bool active = false;   // app running and not paused
    DWORD mode = 0;        // 0 default, 1 clear, 2 tinted, 3 acrylic
    DWORD color = 0x202020;  // 0xRRGGBB
    DWORD opacity = 50;    // 0-100
    bool hideBorder = false;

    // Start menu
    bool startMatch = true;      // use the taskbar's mode/color/opacity
    DWORD startMode = 0;
    DWORD startColor = 0x202020;
    DWORD startOpacity = 50;
    bool startHideBorder = false;
    int startRadius = -1;        // -1 = Windows default

    DWORD StartMode() const { return startMatch ? mode : startMode; }
    DWORD StartColor() const { return startMatch ? color : startColor; }
    DWORD StartOpacity() const { return startMatch ? opacity : startOpacity; }
};

static Settings ReadSettings() {
    Settings s;
    HKEY key;
    if (RegOpenKeyExW(HKEY_CURRENT_USER, L"Software\\TaskbarStyler", 0, KEY_READ, &key) != ERROR_SUCCESS)
        return s;
    auto get = [&](const wchar_t* name, DWORD def) {
        DWORD v = def, size = sizeof(v), type = 0;
        if (RegQueryValueExW(key, name, nullptr, &type, reinterpret_cast<BYTE*>(&v), &size) != ERROR_SUCCESS ||
            type != REG_DWORD)
            v = def;
        return v;
    };
    s.active = get(L"Active", 0) != 0;
    s.mode = get(L"Mode", 0);
    s.color = get(L"Color", 0x202020);
    s.opacity = (std::min)(get(L"Opacity", 50), DWORD{100});
    s.hideBorder = get(L"HideBorder", 0) != 0;
    s.startMatch = get(L"StartMatchTaskbar", 1) != 0;
    s.startMode = get(L"StartMode", 0);
    s.startColor = get(L"StartColor", 0x202020);
    s.startOpacity = (std::min)(get(L"StartOpacity", 50), DWORD{100});
    s.startHideBorder = get(L"StartHideBorder", 0) != 0;
    DWORD radius = get(L"StartCornerRadius", 0xFFFFFFFF);
    s.startRadius = radius > 48 ? -1 : static_cast<int>(radius);
    RegCloseKey(key);
    return s;
}

// ---------------------------------------------------------------- styling

enum class Part {
    TaskbarFill,        // Rectangle#BackgroundFill under Taskbar.TaskbarBackground
    TaskbarStroke,      // Rectangle#BackgroundStroke (the top edge line)
    StartBackground,    // Border#AcrylicBorder: the menu surface, outline and corners
    StartOverlay,       // Border#AcrylicOverlay: extra tint over the content area
    StartShape,         // Border#StartDropShadow / #MainMenuHighContrastBorder: follow the corners
};

static const wchar_t* PartName(Part p) {
    switch (p) {
    case Part::TaskbarFill: return L"taskbar BackgroundFill";
    case Part::TaskbarStroke: return L"taskbar BackgroundStroke";
    case Part::StartBackground: return L"Start AcrylicBorder";
    case Part::StartOverlay: return L"Start AcrylicOverlay";
    default: return L"Start shadow/outline";
    }
}

static wux::Media::Brush Transparent() {
    return wux::Media::SolidColorBrush(winrt::Windows::UI::Colors::Transparent());
}

using AcrylicSource = wux::Media::AcrylicBackgroundSource;

// Is the taskbar and Start menu in dark mode (white text)? Assumes dark if it can't tell.
static bool SystemUsesDarkTheme() {
    DWORD value = 0, size = sizeof(value);
    if (RegGetValueW(HKEY_CURRENT_USER, L"Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize",
                     L"SystemUsesLightTheme", RRF_RT_REG_DWORD, nullptr, &value, &size) != ERROR_SUCCESS)
        return true;
    return value == 0;
}

// Returns the brush for a mode, or nullptr for "Windows default". `source` is the blur source
// of Windows' own brush on that element: the taskbar can only draw an in-app backdrop, the
// Start menu a host backdrop, so we copy whatever Windows uses there.
static wux::Media::Brush MakeBrush(DWORD mode, DWORD color, DWORD opacity,
                                   AcrylicSource source = AcrylicSource::HostBackdrop) {
    uint8_t r = (color >> 16) & 0xFF, g = (color >> 8) & 0xFF, b = color & 0xFF;
    switch (mode) {
    case 1:
        return Transparent();
    case 2:
        return wux::Media::SolidColorBrush(
            winrt::Windows::UI::Color{static_cast<uint8_t>(opacity * 255 / 100), r, g, b});
    case 3: {
        wux::Media::AcrylicBrush acrylic;
        acrylic.BackgroundSource(source);
        acrylic.TintColor(winrt::Windows::UI::Color{255, r, g, b});
        acrylic.TintOpacity(opacity / 100.0);
        // Left on automatic, the luminosity layer is nearly opaque for dark tints and hides
        // the blur. Tie it to the same slider: 0% = clear blur, 100% = solid color.
        acrylic.TintLuminosityOpacity(winrt::box_value(opacity / 100.0).as<winrt::Windows::Foundation::IReference<double>>());
        acrylic.FallbackColor(winrt::Windows::UI::Color{255, r, g, b});
        return acrylic;
    }
    case 4: {
        // Liquid glass: a clear blur that keeps text readable. Like real "liquid glass"
        // designs it shades itself for the text on it: smoky behind the white text of a dark
        // taskbar, milky behind the dark text of a light one. The chosen color is mixed in
        // so it keeps its character, and there's a minimum of frosting so pale wallpapers
        // can't wash the text out. The opacity slider goes from there to frosted, never solid.
        double o = opacity / 100.0;
        uint8_t shade = SystemUsesDarkTheme() ? 0x10 : 0xF4;
        auto mix = [shade](uint8_t c) { return static_cast<uint8_t>(c * 0.4 + shade * 0.6); };
        winrt::Windows::UI::Color tint{255, mix(r), mix(g), mix(b)};
        wux::Media::AcrylicBrush glass;
        glass.BackgroundSource(source);
        glass.TintColor(tint);
        glass.TintOpacity(0.22 + o * 0.33);
        glass.TintLuminosityOpacity(winrt::box_value(0.30 + o * 0.35).as<winrt::Windows::Foundation::IReference<double>>());
        glass.FallbackColor(winrt::Windows::UI::Color{0xD0, tint.R, tint.G, tint.B});
        return glass;
    }
    default:
        return nullptr;
    }
}

constexpr DWORD kGlassMode = 4;

// A white gradient for the glass highlights: `stops` are (offset, alpha) pairs.
static wux::Media::Brush GlassGradient(winrt::Windows::Foundation::Point start, winrt::Windows::Foundation::Point end,
                                       std::initializer_list<std::pair<double, uint8_t>> stops) {
    wux::Media::LinearGradientBrush brush;
    brush.StartPoint(start);
    brush.EndPoint(end);
    for (auto [offset, alpha] : stops) {
        wux::Media::GradientStop stop;
        stop.Color(winrt::Windows::UI::Color{alpha, 255, 255, 255});
        stop.Offset(offset);
        brush.GradientStops().Append(stop);
    }
    return brush;
}

// Taskbar top line: light catching the glass edge, brightest in the middle.
static wux::Media::Brush GlassEdgeHighlight() {
    return GlassGradient({0, 0.5f}, {1, 0.5f}, {{0.0, 0x18}, {0.5, 0xC0}, {1.0, 0x18}});
}

// Start menu outline: a glass rim, brightest at the top-left where the light hits.
static wux::Media::Brush GlassRim() {
    return GlassGradient({0, 0}, {1, 1}, {{0.0, 0xD0}, {0.45, 0x30}, {1.0, 0x78}});
}

// Start menu sheen: a soft reflection across the top. It sits behind the menu's content.
static wux::Media::Brush GlassSheen() {
    return GlassGradient({0.5f, 0}, {0.5f, 1}, {{0.0, 0x30}, {0.3, 0x0A}, {1.0, 0x00}});
}

// C++/WinRT's IInspectable (the bare name is the classic COM interface).
using Insp = winrt::Windows::Foundation::IInspectable;

// One property we may override on an element, and the value we want (nullptr = leave
// Windows' value alone).
struct PropTarget {
    wux::DependencyProperty prop{nullptr};
    Insp value{nullptr};
};

static Insp CornerValue(Settings const& s) {
    if (!s.active || s.startRadius < 0) return nullptr;
    return winrt::box_value(wux::CornerRadiusHelper::FromUniformRadius(s.startRadius));
}

static Insp BrushValue(bool use, wux::Media::Brush const& brush) {
    return use && brush ? Insp(brush) : nullptr;
}

// The properties each part controls. The order must not depend on the settings.
static std::vector<PropTarget> Desired(Part part, Settings const& s,
                                       AcrylicSource source = AcrylicSource::HostBackdrop) {
    using wux::Controls::Border;
    using wux::Shapes::Shape;

    switch (part) {
    case Part::TaskbarFill:
        return {{Shape::FillProperty(), BrushValue(s.active, MakeBrush(s.mode, s.color, s.opacity, source))}};
    case Part::TaskbarStroke: {
        Insp line = nullptr;
        if (s.active && s.hideBorder) line = Transparent();
        else if (s.active && s.mode == kGlassMode) line = GlassEdgeHighlight();
        return {{Shape::FillProperty(), line}};
    }
    case Part::StartBackground: {
        Insp outline = nullptr;
        if (s.active && s.startHideBorder) outline = Transparent();
        else if (s.active && s.StartMode() == kGlassMode) outline = GlassRim();
        return {
            {Border::BackgroundProperty(),
             BrushValue(s.active, MakeBrush(s.StartMode(), s.StartColor(), s.StartOpacity(), source))},
            {Border::BorderBrushProperty(), outline},
            {Border::CornerRadiusProperty(), CornerValue(s)},
        };
    }
    case Part::StartOverlay: {
        // With a custom background, Windows' extra tint would muddy the chosen color.
        // Liquid glass puts a soft sheen there instead.
        Insp overlay = nullptr;
        if (s.active && s.StartMode() == kGlassMode) overlay = GlassSheen();
        else if (s.active && s.StartMode() != 0) overlay = Transparent();
        return {{Border::BackgroundProperty(), overlay}};
    }
    case Part::StartShape:
        return {{Border::CornerRadiusProperty(), CornerValue(s)}};
    }
    return {};
}

static bool SameValue(Insp const& a, Insp const& b) {
    if (a == b) return true;
    if (!a || !b) return false;
    // Value types such as CornerRadius may come back re-boxed.
    using CornerRef = winrt::Windows::Foundation::IReference<wux::CornerRadius>;
    auto ca = a.try_as<CornerRef>(), cb = b.try_as<CornerRef>();
    if (ca && cb) {
        auto x = ca.Value(), y = cb.Value();
        return x.TopLeft == y.TopLeft && x.TopRight == y.TopRight && x.BottomRight == y.BottomRight &&
               x.BottomLeft == y.BottomLeft;
    }
    return false;
}

// Runs work on an element's UI thread. Explorer's XAML islands have a DispatcherQueue;
// UWP processes like the Start menu may only offer the element's CoreDispatcher.
struct UiThread {
    DispatcherQueue queue{nullptr};
    winrt::Windows::UI::Core::CoreDispatcher core{nullptr};

    static UiThread For(wux::DependencyObject const& element) {
        UiThread t;
        t.queue = DispatcherQueue::GetForCurrentThread();
        try {
            t.core = element.Dispatcher();
        } catch (...) {
        }
        return t;
    }

    explicit operator bool() const { return queue || core; }

    void Run(std::function<void()> work) const {
        if (queue) queue.TryEnqueue(work);
        else if (core) core.RunAsync(winrt::Windows::UI::Core::CoreDispatcherPriority::Normal, work);
    }
};

// Our override of one property. Only touched on the element's UI thread.
struct PropState {
    wux::DependencyProperty prop{nullptr};
    Insp ours{nullptr};      // the value we set; null while not overriding
    Insp original{nullptr};  // Windows' latest local value, put back when we stop
    int64_t token = 0;
};

struct Tracked {
    winrt::weak_ref<wux::DependencyObject> element;
    void* identity;
    Part part;
    UiThread ui;
    std::vector<PropState> props;
    AcrylicSource source = AcrylicSource::HostBackdrop;  // copied from Windows' own brush
};
using TrackedPtr = std::shared_ptr<Tracked>;

static std::mutex g_lock;
static std::vector<TrackedPtr>* g_items = new std::vector<TrackedPtr>();  // intentionally leaked

// Latest settings, so property callbacks don't hit the registry.
static std::mutex g_settingsLock;
static Settings* g_settings = nullptr;

static Settings CurrentSettings() {
    std::lock_guard lock(g_settingsLock);
    if (!g_settings) g_settings = new Settings(ReadSettings());
    return *g_settings;
}

static void StoreSettings(Settings const& s) {
    std::lock_guard lock(g_settingsLock);
    if (!g_settings) g_settings = new Settings(s);
    else *g_settings = s;
}

// Set while we change a property, so our own change doesn't trigger the "Windows
// changed it" callback.
static thread_local bool t_applying = false;

struct ApplyingScope {
    ApplyingScope() { t_applying = true; }
    ~ApplyingScope() { t_applying = false; }
};

static void Restore(wux::DependencyObject const& o, PropState& ps) {
    if (!ps.original || ps.original == wux::DependencyProperty::UnsetValue()) o.ClearValue(ps.prop);
    else o.SetValue(ps.prop, ps.original);
    ps.ours = nullptr;
    ps.original = nullptr;
}

// Called on the element's UI thread.
static void Apply(Tracked& t, wux::DependencyObject const& o, Settings const& s) {
    auto desired = Desired(t.part, s, t.source);
    ApplyingScope scope;
    for (size_t i = 0; i < desired.size() && i < t.props.size(); ++i) {
        auto& ps = t.props[i];
        if (auto const& value = desired[i].value) {
            if (!ps.ours) ps.original = o.ReadLocalValue(ps.prop);
            ps.ours = value;
            o.SetValue(ps.prop, value);
        } else if (ps.ours) {
            Restore(o, ps);
        }
    }
}

static void LogReapply(Part part, bool viaStyle) {
    static std::atomic<int> count{0};
    if (++count > 20) return;  // enough to diagnose; don't flood the log
    Log(std::wstring(viaStyle ? L"Windows restyled " : L"Windows reset ") + PartName(part) +
        (viaStyle ? L" through a style or animation; can't override" : L"; re-applied"));
}

// ---- read-back check: what is the element really drawing a few seconds later?

static std::wstring Hex(winrt::Windows::UI::Color c) {
    wchar_t buf[16];
    swprintf_s(buf, L"#%02X%02X%02X%02X", c.A, c.R, c.G, c.B);
    return buf;
}

static std::wstring Describe(Insp const& v) {
    if (!v) return L"null";
    if (v == wux::DependencyProperty::UnsetValue()) return L"unset";
    if (auto b = v.try_as<wux::Media::SolidColorBrush>())
        return L"Solid " + Hex(b.Color()) + (b.Opacity() < 1 ? L" brush-opacity " + std::to_wstring(b.Opacity()).substr(0, 4) : L"");
    if (auto b = v.try_as<wux::Media::AcrylicBrush>())
        return L"Acrylic tint " + Hex(b.TintColor()) + L" x" + std::to_wstring(b.TintOpacity()).substr(0, 4) +
               L" source " + std::to_wstring(static_cast<int>(b.BackgroundSource())) +
               (b.TintLuminosityOpacity() ? L" lum " + std::to_wstring(b.TintLuminosityOpacity().Value()).substr(0, 4) : L"");
    if (auto r = v.try_as<winrt::Windows::Foundation::IReference<wux::CornerRadius>>())
        return L"Corner " + std::to_wstring(static_cast<int>(r.Value().TopLeft));
    return std::wstring(winrt::get_class_name(v));
}

static void LogSettingsOnce(Settings const& s) {
    static std::once_flag once;
    std::call_once(once, [&] {
        wchar_t buf[160];
        swprintf_s(buf, L"Settings: active=%d mode=%u color=#%06X opacity=%u hideLine=%d", s.active, s.mode,
                   s.color, s.opacity, s.hideBorder);
        Log(buf);
    });
}

static void Verify(Tracked const& t) {
    auto e = t.element.get();
    if (!e) {
        Log(std::wstring(L"Check ") + PartName(t.part) + L": element is gone");
        return;
    }
    std::wstring line = std::wstring(L"Check ") + PartName(t.part) + L":";
    if (auto fe = e.try_as<wux::FrameworkElement>()) {
        line += L" " + std::to_wstring(static_cast<int>(fe.ActualWidth())) + L"x" +
                std::to_wstring(static_cast<int>(fe.ActualHeight())) +
                (fe.IsLoaded() ? L" loaded" : L" NOT loaded") +
                (fe.Visibility() == wux::Visibility::Visible ? L"" : L" HIDDEN") +
                L" opacity " + std::to_wstring(fe.Opacity()).substr(0, 4);
    }
    for (auto const& ps : t.props) {
        auto local = e.ReadLocalValue(ps.prop);
        line += L" | ours=" + Describe(ps.ours) + L" local=" + (ps.ours && SameValue(local, ps.ours) ? L"ours" : Describe(local)) +
                L" shown=" + Describe(e.GetValue(ps.prop));
    }
    Log(line);
}

static void VerifyLater(TrackedPtr const& t);

static void PruneLocked() {
    auto& v = *g_items;
    v.erase(std::remove_if(v.begin(), v.end(), [](TrackedPtr const& t) { return !t->element.get(); }), v.end());
}

// Called on the element's UI thread.
static void Track(wux::DependencyObject const& element, Part part) {
    void* id = winrt::get_abi(element.as<winrt::Windows::Foundation::IUnknown>());
    auto t = std::make_shared<Tracked>();
    t->element = winrt::make_weak(element);
    t->identity = id;
    t->part = part;
    t->ui = UiThread::For(element);
    {
        std::lock_guard lock(g_lock);
        PruneLocked();
        for (auto& existing : *g_items)
            if (existing->identity == id) return;
        g_items->push_back(t);
    }
    Log(std::wstring(L"Tracking ") + PartName(part));

    Settings s = CurrentSettings();
    LogSettingsOnce(s);
    for (auto const& d : Desired(part, s)) t->props.push_back({d.prop});

    // Use the same blur source as Windows' own acrylic on this element.
    if (!t->props.empty()) {
        if (auto windowsBrush = element.GetValue(t->props[0].prop).try_as<wux::Media::AcrylicBrush>()) {
            t->source = windowsBrush.BackgroundSource();
            Log(std::wstring(L"  Windows' acrylic on ") + PartName(part) + L" uses source " +
                std::to_wstring(static_cast<int>(t->source)));
        }
    }

    // Windows sometimes resets these properties itself (for example while the taskbar
    // finishes starting up). When it does, remember its value and put ours back.
    std::weak_ptr<Tracked> weak = t;
    for (size_t i = 0; i < t->props.size(); ++i) {
        t->props[i].token = element.RegisterPropertyChangedCallback(
            t->props[i].prop, [weak, i](wux::DependencyObject const& sender, wux::DependencyProperty const&) {
                if (t_applying) return;
                try {
                    auto tracked = weak.lock();
                    if (!tracked) return;
                    auto& ps = tracked->props[i];
                    if (!ps.ours) return;
                    auto local = sender.ReadLocalValue(ps.prop);
                    if (SameValue(local, ps.ours)) {
                        // Our local value is intact, so a style or animation is winning.
                        if (!SameValue(sender.GetValue(ps.prop), ps.ours)) LogReapply(tracked->part, true);
                        return;
                    }
                    ps.original = local;
                    if (auto windowsBrush = local.try_as<wux::Media::AcrylicBrush>();
                        windowsBrush && windowsBrush.BackgroundSource() != tracked->source) {
                        // Windows set its acrylic only now; rebuild ours with its blur source.
                        tracked->source = windowsBrush.BackgroundSource();
                        ps.ours = nullptr;  // keep `original`; Apply re-creates our brush
                        auto saved = ps.original;
                        Apply(*tracked, sender, CurrentSettings());
                        ps.original = saved;
                        LogReapply(tracked->part, false);
                        return;
                    }
                    ApplyingScope scope;
                    sender.SetValue(ps.prop, ps.ours);
                    LogReapply(tracked->part, false);
                } catch (...) {
                }
            });
    }

    Apply(*t, element, s);
    VerifyLater(t);
}

static void VerifyLater(TrackedPtr const& t) {
    std::thread([t] {
        Sleep(4000);
        t->ui.Run([t] {
            try {
                Verify(*t);
            } catch (winrt::hresult_error const& e) {
                Log(L"Check failed: " + std::wstring(e.message()));
            } catch (...) {
                Log(L"Check failed");
            }
        });
    }).detach();
}

static void ApplyAll() {
    Settings s = ReadSettings();
    StoreSettings(s);
    {
        wchar_t buf[200];
        swprintf_s(buf, L"Applying: active=%d mode=%u color=#%06X opacity=%u | start match=%d mode=%u", s.active,
                   s.mode, s.color, s.opacity, s.startMatch, s.startMode);
        Log(buf);
    }
    std::vector<TrackedPtr> copy;
    {
        std::lock_guard lock(g_lock);
        PruneLocked();
        copy = *g_items;
    }
    for (auto const& t : copy) {
        t->ui.Run([t, s] {
            try {
                if (auto element = t->element.get()) Apply(*t, element, s);
            } catch (winrt::hresult_error const& e) {
                Log(std::wstring(L"Apply failed on ") + PartName(t->part) + L": " + std::wstring(e.message()));
            } catch (...) {
                Log(std::wstring(L"Apply failed on ") + PartName(t->part));
            }
        });
    }
}

// ---------------------------------------------------------------- layout snapshots

// XAML roots seen in this process, so the tree can be dumped on request.
struct Root {
    winrt::weak_ref<winrt::Windows::Foundation::IInspectable> element;
    UiThread ui;
};
static std::mutex g_rootLock;
static std::vector<Root>* g_roots = new std::vector<Root>();  // intentionally leaked

static std::wstring BrushName(wux::Media::Brush const& brush) {
    return brush ? std::wstring(winrt::get_class_name(brush)) : std::wstring();
}

static void DumpTree(wux::DependencyObject const& o, int depth, std::wstring& out, int& count) {
    if (++count > 6000 || depth > 60) return;
    std::wstring line(depth * 2, L' ');
    line += winrt::get_class_name(o);
    if (auto fe = o.try_as<wux::FrameworkElement>()) {
        auto name = fe.Name();
        if (!name.empty()) line += L"#" + std::wstring(name);
        if (fe.ActualWidth() > 0) {
            line += L" (" + std::to_wstring(static_cast<int>(fe.ActualWidth())) + L"x" +
                    std::to_wstring(static_cast<int>(fe.ActualHeight())) + L")";
        }
    }
    std::wstring brush;
    if (auto b = o.try_as<wux::Controls::Border>()) brush = BrushName(b.Background());
    else if (auto p = o.try_as<wux::Controls::Panel>()) brush = BrushName(p.Background());
    else if (auto c = o.try_as<wux::Controls::Control>()) brush = BrushName(c.Background());
    else if (auto s = o.try_as<wux::Shapes::Shape>()) brush = BrushName(s.Fill());
    if (!brush.empty()) line += L" bg=" + brush;
    out += line + L"\r\n";

    int children = wux::Media::VisualTreeHelper::GetChildrenCount(o);
    for (int i = 0; i < children; ++i)
        DumpTree(wux::Media::VisualTreeHelper::GetChild(o, i), depth + 1, out, count);
}

static void DumpAll() {
    // Also report what every tracked element is drawing right now (in "Windows default"
    // mode this shows Windows' own brushes).
    {
        std::vector<TrackedPtr> items;
        {
            std::lock_guard lock(g_lock);
            PruneLocked();
            items = *g_items;
        }
        for (auto const& t : items) t->ui.Run([t] {
            try {
                Verify(*t);
            } catch (...) {
            }
        });
    }

    std::vector<Root> roots;
    {
        std::lock_guard lock(g_rootLock);
        roots = *g_roots;
    }
    Log(L"Layout snapshot: " + std::to_wstring(roots.size()) + L" root(s)");
    for (auto const& r : roots) {
        if (!r.ui) {
            Log(L"  root has no UI dispatcher");
            continue;
        }
        r.ui.Run([r] {
            try {
                auto insp = r.element.get();
                if (!insp) return;
                // A Window isn't part of the visual tree itself; start from its content.
                wux::DependencyObject root{nullptr};
                if (auto window = insp.try_as<wux::Window>()) root = window.Content();
                else root = insp.try_as<wux::DependencyObject>();
                if (!root) return;
                std::wstring out = L"----- tree -----\r\n";
                int count = 0;
                DumpTree(root, 0, out, count);
                LogRaw(out);
            } catch (winrt::hresult_error const& e) {
                Log(L"Snapshot failed: " + std::wstring(e.message()));
            } catch (...) {
                Log(L"Snapshot failed");
            }
        });
    }
}

// ---------------------------------------------------------------- change notifications

static DWORD ReadDword(const wchar_t* name) {
    DWORD v = 0, size = sizeof(v);
    RegGetValueW(HKEY_CURRENT_USER, L"Software\\TaskbarStyler", name, RRF_RT_REG_DWORD, nullptr, &v, &size);
    return v;
}

static void StartListeners() {
    static std::once_flag once;
    std::call_once(once, [] {
        // Explorer: the named event doubles as the tray app's "already hooked" check.
        if (!IsStartMenuProcess()) {
            if (HANDLE ev = CreateEventW(nullptr, FALSE, FALSE, L"Local\\TaskbarStyler_Apply")) {
                std::thread([ev] {
                    while (WaitForSingleObject(ev, INFINITE) == WAIT_OBJECT_0) {
                        try {
                            ApplyAll();
                        } catch (...) {
                        }
                    }
                }).detach();
            }
        }

        // Everywhere: re-apply whenever the settings key changes. Sandboxed processes like
        // the Start menu can't open the tray app's event, but they can watch the key.
        std::thread([] {
            HKEY key;
            if (RegOpenKeyExW(HKEY_CURRENT_USER, L"Software\\TaskbarStyler", 0, KEY_READ | KEY_NOTIFY, &key) !=
                ERROR_SUCCESS) {
                Log(L"Can't open the settings key; live updates are off.");
                return;
            }
            HANDLE changed = CreateEventW(nullptr, FALSE, FALSE, nullptr);
            DWORD lastDump = ReadDword(L"DumpRequest");
            auto arm = [&] {
                return RegNotifyChangeKeyValue(key, FALSE, REG_NOTIFY_CHANGE_LAST_SET, changed, TRUE) == ERROR_SUCCESS;
            };
            // One save writes about a dozen values, each its own notification. Re-arm after every
            // wake and only apply once the key has been quiet for 60 ms, so a save applies once.
            if (!arm()) return;
            while (WaitForSingleObject(changed, INFINITE) == WAIT_OBJECT_0) {
                if (!arm()) return;
                while (WaitForSingleObject(changed, 60) == WAIT_OBJECT_0) {
                    if (!arm()) return;
                }
                try {
                    DWORD dump = ReadDword(L"DumpRequest");
                    if (dump != lastDump) {
                        lastDump = dump;
                        DumpAll();
                    }
                    ApplyAll();
                } catch (...) {
                }
            }
        }).detach();
    });
}

// ---------------------------------------------------------------- tree helpers

static bool HasAncestor(wux::DependencyObject o, std::wstring_view className) {
    for (int i = 0; i < 10 && o; ++i) {
        o = wux::Media::VisualTreeHelper::GetParent(o);
        if (o && winrt::get_class_name(o) == className) return true;
    }
    return false;
}

// Elements we restyle, identified by type, x:Name and the host control they live under.
// Found with the layout snapshot ("Capture layout snapshot" in the tray menu).
struct Target {
    std::wstring_view type, name, host;
    Part part;
};

static constexpr std::wstring_view kRect = L"Windows.UI.Xaml.Shapes.Rectangle";
static constexpr std::wstring_view kBorder = L"Windows.UI.Xaml.Controls.Border";
static constexpr std::wstring_view kTaskbarHost = L"Taskbar.TaskbarBackground";
static constexpr std::wstring_view kStartHost = L"StartMenu.StartBlendedFlexFrame";

static constexpr Target kTargets[] = {
    {kRect, L"BackgroundFill", kTaskbarHost, Part::TaskbarFill},
    {kRect, L"BackgroundStroke", kTaskbarHost, Part::TaskbarStroke},
    {kBorder, L"AcrylicBorder", kStartHost, Part::StartBackground},
    {kBorder, L"AcrylicOverlay", kStartHost, Part::StartOverlay},
    {kBorder, L"StartDropShadow", kStartHost, Part::StartShape},
    {kBorder, L"MainMenuHighContrastBorder", kStartHost, Part::StartShape},
};

static const Target* FindTarget(std::wstring_view type, std::wstring_view name) {
    for (auto const& t : kTargets)
        if (t.type == type && t.name == name) return &t;
    return nullptr;
}

static bool IsHost(std::wstring_view type) { return type == kTaskbarHost || type == kStartHost; }

static void ScanForTargets(wux::DependencyObject const& root, std::wstring_view host, int depth) {
    int count = wux::Media::VisualTreeHelper::GetChildrenCount(root);
    for (int i = 0; i < count; ++i) {
        auto child = wux::Media::VisualTreeHelper::GetChild(root, i);
        if (auto fe = child.try_as<wux::FrameworkElement>()) {
            auto name = fe.Name();
            if (auto t = FindTarget(winrt::get_class_name(child), name); t && t->host == host) Track(child, t->part);
        }
        if (depth < 8) ScanForTargets(child, host, depth + 1);
    }
}

// ---------------------------------------------------------------- XAML diagnostics

struct VisualTreeWatcher : winrt::implements<VisualTreeWatcher, IVisualTreeServiceCallback2> {
    explicit VisualTreeWatcher(winrt::com_ptr<IUnknown> const& site) {
        m_diag = site.as<IXamlDiagnostics>();
        m_service = site.as<IVisualTreeService3>();
    }

    void Start() {
        // AdviseVisualTreeChange must not run on the UI thread or it can hang.
        auto self = get_strong();
        std::thread([self] {
            HRESULT hr = self->m_service->AdviseVisualTreeChange(self.get());
            if (FAILED(hr)) Log(L"AdviseVisualTreeChange failed: " + std::to_wstring(hr));
        }).detach();
    }

    HRESULT STDMETHODCALLTYPE OnVisualTreeChange(ParentChildRelation relation, VisualElement element,
                                                 VisualMutationType mutation) override {
        try {
            if (mutation != Add) return S_OK;
            std::wstring_view type = element.Type ? element.Type : L"";
            std::wstring_view name = element.Name ? element.Name : L"";

            if (relation.Parent == 0) RememberRoot(element.Handle);
            if (type.starts_with(L"Taskbar.")) LogTypeOnce(type);

            const Target* target = FindTarget(type, name);
            bool isHost = IsHost(type);
            if (!target && !isHost) return S_OK;

            winrt::Windows::Foundation::IInspectable insp;
            if (FAILED(m_diag->GetIInspectableFromHandle(
                    element.Handle, reinterpret_cast<::IInspectable**>(winrt::put_abi(insp)))))
                return S_OK;
            auto obj = insp.try_as<wux::DependencyObject>();
            if (!obj) return S_OK;

            if (target) {
                if (HasAncestor(obj, target->host)) Track(obj, target->part);
            } else {
                // The host's children may not be attached yet; scan once the dispatcher is idle.
                auto weak = winrt::make_weak(obj);
                std::wstring hostType(type);
                UiThread::For(obj).Run([weak, hostType] {
                    try {
                        if (auto h = weak.get()) ScanForTargets(h, hostType, 0);
                    } catch (...) {
                    }
                });
            }
        } catch (...) {
        }
        return S_OK;
    }

    HRESULT STDMETHODCALLTYPE OnElementStateChanged(InstanceHandle, VisualElementState, LPCWSTR) override {
        return S_OK;
    }

private:
    void RememberRoot(InstanceHandle handle) {
        winrt::Windows::Foundation::IInspectable insp;
        if (FAILED(m_diag->GetIInspectableFromHandle(handle, reinterpret_cast<::IInspectable**>(winrt::put_abi(insp)))))
            return;
        UiThread ui;
        if (auto window = insp.try_as<wux::Window>()) {
            ui.queue = DispatcherQueue::GetForCurrentThread();
            ui.core = window.Dispatcher();
        } else if (auto element = insp.try_as<wux::DependencyObject>()) {
            ui = UiThread::For(element);
        } else {
            return;
        }
        Log(std::wstring(L"Root ") + std::wstring(winrt::get_class_name(insp)) +
            (ui.queue ? L" [DispatcherQueue]" : ui.core ? L" [CoreDispatcher]" : L" [no dispatcher]"));
        std::lock_guard lock(g_rootLock);
        g_roots->push_back({winrt::make_weak(insp), ui});
    }

    static void LogTypeOnce(std::wstring_view type) {
        static std::mutex m;
        static auto* seen = new std::set<std::wstring>();
        std::lock_guard lock(m);
        if (seen->insert(std::wstring(type)).second) Log(L"Seen type: " + std::wstring(type));
    }

    winrt::com_ptr<IXamlDiagnostics> m_diag;
    winrt::com_ptr<IVisualTreeService3> m_service;
};

static std::vector<winrt::com_ptr<VisualTreeWatcher>>* g_watchers =
    new std::vector<winrt::com_ptr<VisualTreeWatcher>>();  // intentionally leaked

struct Tap : winrt::implements<Tap, IObjectWithSite> {
    HRESULT STDMETHODCALLTYPE SetSite(IUnknown* site) override {
        try {
            m_site.copy_from(site);
            if (site) {
                Log(L"Attached");
                auto watcher = winrt::make_self<VisualTreeWatcher>(m_site);
                watcher->Start();
                g_watchers->push_back(watcher);
                StartListeners();
            }
            return S_OK;
        } catch (...) {
            return winrt::to_hresult();
        }
    }

    HRESULT STDMETHODCALLTYPE GetSite(REFIID riid, void** ppv) override {
        if (!ppv) return E_POINTER;
        *ppv = nullptr;
        return m_site ? m_site->QueryInterface(riid, ppv) : E_FAIL;
    }

private:
    winrt::com_ptr<IUnknown> m_site;
};

struct TapFactory : winrt::implements<TapFactory, IClassFactory> {
    HRESULT STDMETHODCALLTYPE CreateInstance(IUnknown* outer, REFIID riid, void** ppv) override {
        try {
            if (!ppv) return E_POINTER;
            *ppv = nullptr;
            if (outer) return CLASS_E_NOAGGREGATION;
            return winrt::make_self<Tap>()->QueryInterface(riid, ppv);
        } catch (...) {
            return winrt::to_hresult();
        }
    }
    HRESULT STDMETHODCALLTYPE LockServer(BOOL) override { return S_OK; }
};

// ---------------------------------------------------------------- exports

STDAPI DllGetClassObject(REFCLSID clsid, REFIID riid, LPVOID* ppv) {
    try {
        if (!ppv) return E_POINTER;
        *ppv = nullptr;
        if (clsid != CLSID_TaskbarStylerTap) return CLASS_E_CLASSNOTAVAILABLE;
        return winrt::make_self<TapFactory>()->QueryInterface(riid, ppv);
    } catch (...) {
        return winrt::to_hresult();
    }
}

STDAPI DllCanUnloadNow() { return S_FALSE; }  // never unload from explorer
