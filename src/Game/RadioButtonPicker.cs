using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Overwatch.Game
{
    internal sealed partial class RadioSettingsPage
    {
        const int RowsPerPage = 6;
        DirectPicker _directPicker;
        readonly DirectPicker.Row[] _directRows = new DirectPicker.Row[RowsPerPage];
        enum PickerSource {Game, Standard, DirectInput}
        PickerSource _source;
        GameControllers _gamePicker;
        TMP_Text _inventory;
        float _directDeadline;
        int ChoiceCount => _gamePicker?.Rows.Count ?? _directPicker?.Rows.Count ?? _listener.Choices.Count;
        RectTransform _picker;
        readonly Button[] _pickButtons = new Button[RowsPerPage];
        readonly TMP_Text[] _pickLabels = new TMP_Text[RowsPerPage];
        readonly RadioBindingCapture.Choice[] _shownButtons = new RadioBindingCapture.Choice[RowsPerPage];
        Button _previousButtons, _nextButtons;
        TMP_Text _pickerStatus;
        int _buttonPage;
        float _refreshButtons;
        string[] _controllers;

        static void Position(Transform item, float x, float top, float width, float height)
        {
            var r = (RectTransform)item;
            r.anchorMin = new Vector2(x, 1-top-height);
            r.anchorMax = new Vector2(x+width, 1-top);
            r.offsetMin = r.offsetMax = Vector2.zero;
        }
        TMP_Text PickerText(Transform parent, string caption, float top, float height, int size, Color color)
        {
            var text = Label(parent, caption, size, color);
            Position(text.transform, .04f, top, .92f, height);
            text.alignment = TextAlignmentOptions.Center;
            text.enableAutoSizing = true;
            text.fontSizeMin = 11;
            text.fontSizeMax = size;
            return text;
        }

        // A joystick can also trigger Unity's Submit event. Only a pointer click
        // may select a candidate. Keep the regular settings page out of navigation.
        Button PickerButton(Transform panel, string title, Action action, float x, float y, float w, float h)
        {
            var button = Button(panel, title, () =>
            {
                if (_picker != null && Application.isFocused && Input.GetMouseButtonUp(0)) action();
                UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(null);
            });
            Position(button.transform, x, y, w, h);
            return button;
        }

        void ShowPicker()
        {
            if (_source != PickerSource.Standard)
            {
                if (_source == PickerSource.Game) _gamePicker = new GameControllers();
                else _directPicker = new DirectPicker();
                _directDeadline = Time.unscaledTime + 90;
                DirectRadio.SetPicker(true);
            }
            _buttonPage = 0;
            _refreshButtons = 0;
            _controllers = Input.GetJoystickNames() ?? Array.Empty<string>();
            _picker = Rect("Choose radio button", transform);
            Stretch(_picker);
            Image(_picker, Panel);
            var panel = Rect("Detected buttons", _picker);
            Position(panel, .05f, .035f, .90f, .93f);
            Image(panel, new Color(.063f,.096f,.114f));
            PickerText(panel, _capture.Label + "   /   " + (_gamePicker != null ? "Nuclear Option (Rewired)" : _directPicker != null ? "Windows DirectInput" : DeviceName(_bindingDevice, _controllers) ?? "Disconnected"),
                .02f,.08f,24,Accent);
            PickerText(panel, "Hold your button, then click its row with the mouse. Ignore inputs that repeat on their own.",
                .10f,.066f,17,TextColor);
            _inventory = PickerText(panel, _gamePicker != null ? "Reading game controllers…" : _directPicker != null ? "All Windows controllers   ·   Buttons 1–128 and POV hats   ·   Esc cancels"
                : "Unity buttons 0–19   ·   Choose Game for extended controllers. Esc cancels.",
                .166f,.052f,15,Dim);
            for (int i=0; i<RowsPerPage; i++)
            {
                int row = i;
                var button = PickerButton(panel, "", () => PickButton(row), .04f,.24f+i*.081f,.92f,.071f);
                _pickButtons[i] = button;
                _pickLabels[i] = button.GetComponentInChildren<TMP_Text>();
                _shownButtons[i] = null;
                button.gameObject.SetActive(false);
            }
            _pickerStatus = PickerText(panel, "Listening for joystick buttons…", .735f,.083f,16,Accent);
            _previousButtons = PickerButton(panel, "Previous", () => ChangePage(-1), .04f,.852f,.11f,.095f);
            _nextButtons = PickerButton(panel, "Next", () => ChangePage(1), .16f,.852f,.09f,.095f);
            void Source(string text,PickerSource mode,float x,float width)
            {
                var button=PickerButton(panel,text,() =>
                {
                    ClosePicker();
                    _source=mode;
                    StartListener(_bindingDevice);
                },x,.852f,width,.095f);
                button.interactable = _source!=mode;
            }
            Source("Game",PickerSource.Game,.26f,.10f);
            Source("Standard",PickerSource.Standard,.37f,.125f);
            Source("DirectInput",PickerSource.DirectInput,.505f,.135f);
            PickerButton(panel, "Keyboard / mouse", () =>
            {
                ClosePicker();
                StartListener(RadioBindingCapture.KeyboardMouse);
            }, .65f,.852f,.19f,.095f);
            PickerButton(panel, "Cancel", () => CancelBinding("Binding unchanged."), .85f,.852f,.11f,.095f);
            _root.gameObject.SetActive(false);
            DrawChoices(Time.unscaledTime);
        }
        void ClosePicker()
        {
            if (_picker == null) return;
            if (_directPicker != null || _gamePicker != null)
            {
                DirectRadio.SetPicker(false);
                _directPicker = null;
                _gamePicker = null;
                _inventory = null;
                Array.Clear(_directRows,0,_directRows.Length);
            }
            _picker.gameObject.SetActive(false);
            Object.Destroy(_picker.gameObject);
            _picker = null;
            _controllers = null;
            Array.Clear(_shownButtons, 0, _shownButtons.Length);
            if (_root != null) _root.gameObject.SetActive(true);
        }
        void ChangePage(int direction)
        {
            int next = _buttonPage + direction;
            if (next >= 0 && next * RowsPerPage < ChoiceCount)
            {
                _buttonPage = next;
                _refreshButtons = 0;
                DrawChoices(Time.unscaledTime);
            }
        }
        void DrawChoices(float now)
        {
            if (now < _refreshButtons) return;
            _refreshButtons = now + .125f;
            if (_directPicker != null || _gamePicker != null)
            {
                DrawDirect(now);
                return;
            }
            var choices = _listener.Choices;
            int start = _buttonPage * RowsPerPage;
            for (int i=0; i<RowsPerPage; i++)
            {
                var choice = start+i < choices.Count ? choices[start+i] : null;
                if (choice != _shownButtons[i])
                {
                    _shownButtons[i] = choice;
                    _pickButtons[i].gameObject.SetActive(choice != null);
                }
                if (choice == null) continue;
                int slot = RadioBindingCapture.Slot(choice.Key);
                string device = slot == 0 ? "Any joystick" : DeviceName(slot, _controllers) ?? "J" + slot;
                if (device.Length > 42) device = device.Substring(0,39) + "…";
                string mods = choice.Modifiers.Length == 0 ? "" : string.Join(" + ",choice.Modifiers) + " + ";
                bool holding = choice.Holding(now);
                var label = _pickLabels[i];
                string caption = device + "     /     " + mods + "Button " + RadioBindingCapture.Number(choice.Key)
                    + "     /     " + choice.Count + (choice.Count == 1 ? " press" : " presses")
                    + (holding ? "     HELD" : "");
                if (label.text != caption) label.text = caption;
                label.color = holding ? Accent : TextColor;
            }
            int pages = (choices.Count + RowsPerPage - 1) / RowsPerPage;
            _previousButtons.interactable = start > 0;
            _nextButtons.interactable = _buttonPage + 1 < pages;
            _pickerStatus.text = choices.Count == 0
                ? "Waiting for a button. If none appears, click DirectInput or try Any device."
                : "Page " + (_buttonPage+1) + " of " + pages + "     ·     Click a row to select, then Apply to save.";
        }
        void DrawDirect(float now)
        {
            int start = _buttonPage * RowsPerPage;
            for (int i=0; i<RowsPerPage; i++)
            {
                var row = start+i < ChoiceCount ? (_gamePicker?.Rows ?? _directPicker.Rows)[start+i] : null;
                _directRows[i] = row;
                _pickButtons[i].gameObject.SetActive(row != null);
                if (row == null) continue;
                var label = _pickLabels[i];
                string name = row.DeviceName;
                if (name.Length>36) name=name.Substring(0,33)+"…";
                string title = name+"   /   "+row.Binding+"   /   "+row.Count+
                    (row.Count==1 ? " press" : " presses")+(row.Held(now) ? "   HELD" : "");
                if(label.text!=title)label.text=title;
                label.color=row.Held(now)?Accent:TextColor;
            }
            int pages = (ChoiceCount+RowsPerPage-1)/RowsPerPage;
            _previousButtons.interactable = start > 0;
            _nextButtons.interactable = _buttonPage+1 < pages;
            if (_gamePicker != null)
                _inventory.text = _gamePicker.Inventory.Length>0 ? _gamePicker.Inventory : "Try opening this screen while in a solo flight.";
            _pickerStatus.text = (_gamePicker?.Status ?? DirectRadio.Status) + (pages == 0 ? "" :
                "   ·   Page "+(_buttonPage+1)+" of "+pages);
        }
        void PickButton(int row)
        {
            if (_directPicker != null || _gamePicker != null)
            {
                if (Input.GetKeyDown(KeyCode.Escape) || Time.unscaledTime>=_directDeadline) return;
                DirectBinding chosen;
                if (_gamePicker!=null)
                {
                    _gamePicker.Sample(Time.unscaledTime);
                    chosen=_gamePicker.Pick(_directRows[row]);
                }
                else
                {
                    DirectRadio.Sample();
                    chosen=_directPicker.Pick(DirectRadio.Devices,_directRows[row]);
                }
                if (chosen == null) { CancelBinding("Device missing or ambiguous. Try DirectInput."); return; }
                _capture.Draft = chosen;
                _notice.text = "Selected " + chosen + ". Click Apply to save.";
                StopCapture();
                return;
            }
            var choice = _shownButtons[row];
            if (choice == null || Input.GetKeyDown(KeyCode.Escape)) return;
            int slot = RadioBindingCapture.Slot(choice.Key);
            if (slot > 0 && DeviceName(slot, _controllers) != DeviceName(slot, Input.GetJoystickNames()))
            {
                CancelBinding("Device changed. Select your controller again.");
                return;
            }
            if (_listener.Choose(choice, Time.unscaledTime, Application.isFocused)) FinishBinding();
        }
    }
}
