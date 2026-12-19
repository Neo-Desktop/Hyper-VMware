# Light and Dark Themes

The application has a light theme and a dark theme. It uses the same theme as Windows, and it changes the theme immediately when the Windows setting changes.

## 1. Select the theme

1. Open the Windows settings.
2. Go to Personalization > Colors.
3. In "Choose your default app mode", select Light or Dark.

All open windows of the application change their colors immediately. You do not have to start the application again. The title bars also change, on Windows 10 version 1809 and later.

## 2. How the theme changes

| Part | Function |
|---|---|
| `Themes/Colors.Light.xaml`, `Themes/Colors.Dark.xaml` | The palettes. Each palette has the same brush keys, for example `PaneBrush`, `TextBrush` and `AccentBrush`. The dark palette also sets the Windows system color keys, so that controls with no style of their own also become dark. |
| `Themes/Controls.xaml` | The styles of the standard WPF controls. The standard Windows templates have fixed light colors. Thus buttons, check boxes, radio buttons, combo boxes, group boxes, menus, tabs, column headers, lists, list items, tree items and scroll bars have their own templates. A disabled list keeps the pane color and dims its items. List, drop-down, tree and data grid items use `ItemHoverBrush`, `ItemSelectedBrush` and `ItemSelectedInactiveBrush` under the normal text color. Menus have no scroll bar: when a menu is higher than the screen, it shows an up arrow and a down arrow (`MenuScrollViewer`). Scroll bars use `ScrollBarTrackBrush` and the `ScrollBarThumb` keys. |
| `Themes/Workstation.xaml` | The named styles of the application, for example `ToolButton`, `HomeTile` and `SectionHeader`. |
| `WindowsSystemThemeSource` | Reads the DWORD value `AppsUseLightTheme` of `HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize` (0 is dark). It reads the value again when `SystemEvents.UserPreferenceChanged` occurs with the category `General`. |
| `ThemeManager` | Puts the palette of the theme into the first merged dictionary of the application resources. It keeps each palette after the first load, so a change replaces one reference only. It sets the title bar of each window with `DwmSetWindowAttribute` (`DWMWA_USE_IMMERSIVE_DARK_MODE`). |

## 3. Rules for views

- Use the palette brushes with `DynamicResource`, not `StaticResource`. A `StaticResource` keeps the color of the theme that was active when the view loaded.
- Do not write color values in a view. Add a key to both palettes, with a light and a dark value.
- A style for a control that `Controls.xaml` styles must have `BasedOn="{StaticResource {x:Type ...}}"`, or its own template.
- In code, use `SetResourceReference` with the palette key, not `FindResource`.

`ThemeTests` makes sure of these rules. It also makes sure that text has a contrast of at least 4.5 to 1 in both palettes, also on an item under the mouse and on a selected item.

## 4. Screenshots

The screenshot tool (`tools/Screenshot`) writes each view in the light theme, then changes to the dark theme and writes `home-dark.png`, `vm-tab-dark.png`, `disk-utilities-dark.png` and the dark settings pages. The build workflow keeps these files as the `screenshots` artifact.
