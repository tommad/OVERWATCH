using System;
using System.IO;
using System.Threading.Tasks;
using Overwatch.Support;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Overwatch.Game
{
    internal sealed partial class RadioSettingsPage
    {
        TMP_Text _updateHint, _updateResult, _reportResult;
        Button _check, _send, _edit, _preview;
        TMP_InputField _description, _discord;
        Task<BugReport> _preparing;
        BugReport _review;
        string _draft = "", _contact = "", _error = "";
        int _page;
        Version _shownRelease;
        const int PageSize = 1400;

        void BuildSupport()
        {
            var desk = Plugin.SupportDesk;
            if (desk == null) return;
            var card = TutorialStack("Updates", _rows);
            Image(card, new Color(.08f,.105f,.12f));
            TutorialText(card, "Updates   /   Installed " + Plugin.DisplayVersion, 22, TextColor);
            _updateResult = TutorialText(card, desk.UpdateStatus, 17, Accent);
            var controls = TutorialButtonRow(card);
            _check = Button(controls, "Check now", () => desk.Check(Time.unscaledTime));
            Button(controls, "Open GitHub releases", () => Application.OpenURL(SupportHttp.Releases));
            Button(controls, Plugin.Cfg.CheckForUpdates.Value ? "Auto check ON" : "Auto check OFF", () =>
            {
                Plugin.Cfg.CheckForUpdates.Value = !Plugin.Cfg.CheckForUpdates.Value;
                Plugin.Cfg.Save();
                Build();
            });
            TutorialText(card, "Auto check contacts GitHub once at the main menu. You choose when to download and install.", 15, Dim);

            var report = TutorialStack("Bug report", _rows);
            Image(report, new Color(.08f,.105f,.12f));
            TutorialText(report, "Report a bug", 22, TextColor);
            TutorialText(report, desk.Endpoint == null
                ? "Discord delivery is not configured for this build. Review and copy your report to share it manually."
                : "Send to OVERWATCH support on Discord via " + desk.Endpoint.Host + ". Other people with channel access can read your report.", 16, Dim);
            if (_review == null)
            {
                TutorialText(report, "What happened? Include the mission, station, what you tried and what you expected. Leave out personal information and passwords.", 17, TextColor);
                _description = ReportInput(report, "Bug description", true, _draft, value => _draft = value);
                TutorialText(report, "Discord username (optional)", 17, TextColor);
                _discord = ReportInput(report, "Discord username", false, _contact, value => _contact = value);
                TutorialText(report, "Share your username if you'd like a reply. Anyone in the support channel can see it.", 16, Dim);
                TutorialText(report, "Review adds recent OVERWATCH entries from BepInEx/LogOutput.log. Filtering can miss names or speech. Check the text before sharing.", 16, Dim);
                var actions = TutorialButtonRow(report);
                _preview = Button(actions, "Review report and log", PrepareReport, true);
                Button(actions, "Clear", () =>
                {
                    if (_preparing != null) return;
                    _draft = _contact = _error = "";
                    _description.SetTextWithoutNotify("");
                    _discord.SetTextWithoutNotify("");
                });
            }
            else
            {
                TutorialText(report, _review.HasLog ? "Review the exact report and filtered log below before sending." :
                    "No log is attached. Review the exact report below before sending.", 17, TextColor);
                var actions = TutorialButtonRow(report);
                _edit = Button(actions, desk.Sent ? "New report" : "Back to edit", () =>
                {
                    if (desk.Sending) return;
                    if (desk.Sent) _draft = _contact = "";
                    desk.NewReport(); _review = null; _error = ""; Build();
                });
                Button(actions, "Copy report", () => { GUIUtility.systemCopyBuffer = _review.Text; _error = "Copied to clipboard."; });
                if (desk.Endpoint != null)
                    _send = Button(actions, _review.HasLog ? "Send log to Discord" : "Send report only", () =>
                    {
                        _error = "";
                        desk.Send(_review, Time.unscaledTime);
                    }, true);
            }
            _reportResult = TutorialText(report, "", 16, Accent);
            if (_review != null)
            {
                int pages = (_review.Text.Length + PageSize - 1) / PageSize;
                if (pages > 1)
                {
                    var nav = TutorialButtonRow(report);
                    Button(nav, "Previous", () => { _page--; Build(); }).interactable = _page > 0;
                    Label(nav, "Page " + (_page + 1) + " of " + pages, 16, Dim).alignment = TextAlignmentOptions.Center;
                    Button(nav, "Next", () => { _page++; Build(); }).interactable = _page + 1 < pages;
                }
                int start = _page * PageSize;
                TutorialText(report, _review.Text.Substring(start, Math.Min(PageSize, _review.Text.Length - start)), 15, TextColor);
            }
            RefreshSupport();
        }

        TMP_InputField ReportInput(Transform parent, string name, bool multiline, string initial, Action<string> changed)
        {
            var box = Rect(name, parent);
            var layout = box.gameObject.AddComponent<LayoutElement>();
            layout.minHeight = layout.preferredHeight = multiline ? 118 : 42;
            var background = Image(box, new Color(.115f,.155f,.17f));
            background.raycastTarget = true;
            var field = box.gameObject.AddComponent<TMP_InputField>();
            field.targetGraphic = background;
            // Allow pasted display names to be validated instead of silently truncating to another user's name.
            field.characterLimit = multiline ? BugReport.DescriptionLimit : 128;
            field.lineType = multiline ? TMP_InputField.LineType.MultiLineNewline : TMP_InputField.LineType.SingleLine;
            field.richText = false;
            var view = Rect(name + " viewport", box);
            Stretch(view);
            view.offsetMin = new Vector2(12, 6); view.offsetMax = new Vector2(-12, -6);
            view.gameObject.AddComponent<RectMask2D>();
            field.textViewport = view;
            var text = Label(view, "", 17);
            text.enableWordWrapping = multiline;
            text.alignment = multiline ? TextAlignmentOptions.TopLeft : TextAlignmentOptions.Left;
            text.overflowMode = TextOverflowModes.Overflow;
            Stretch(text.rectTransform);
            field.textComponent = text;
            field.SetTextWithoutNotify(initial);
            field.onValueChanged.AddListener(value => changed(value));
            return field;
        }

        void PrepareReport()
        {
            if (_preparing != null || _review != null) return;
            if (!BugReport.TryDiscord(_contact, out var contact)) { _error = BugReport.DiscordError; return; }
            string description = _draft;
            string game = Application.version;
            string log = Path.Combine(BepInEx.Paths.BepInExRootPath, "LogOutput.log");
            _error = "";
            Plugin.SupportDesk.NewReport();
            _preparing = Task.Run(() =>
            {
                try { return BugReport.Prepare(description, Plugin.Version, game, log, contact); }
                catch (Exception) { return null; }
            });
        }

        void RefreshSupport()
        {
            var desk = Plugin.SupportDesk;
            if (desk == null) return;
            if (_updateHint != null && _shownRelease != desk.NewVersion)
            {
                _shownRelease = desk.NewVersion;
                if (desk.NewVersion != null)
                {
                    _updateHint.text = "Update available! OVERWATCH " + desk.NewVersion + "   /   See Support";
                    _updateHint.color = Accent;
                }
                else
                {
                    _updateHint.text = "Radio, voice controls and cockpit display";
                    _updateHint.color = Dim;
                }
            }
            if (_group != "Support" || _updateResult == null) return;
            if (_preparing != null && _preparing.IsCompleted)
            {
                _review = _preparing.Result; _preparing = null; _page = 0;
                if (_review != null) { Build(); return; }
                _error = "Could not prepare the report. Describe the issue without private information and try again.";
            }
            float now = Time.unscaledTime;
            _check.interactable = desk.CanCheck(now);
            _updateResult.text = desk.UpdateStatus;
            if (_review == null)
            {
                _description.interactable = _preparing == null;
                _discord.interactable = _preparing == null;
                _preview.interactable = _preparing == null && !string.IsNullOrWhiteSpace(_draft);
            }
            else
            {
                _edit.interactable = !desk.Sending;
                if (_send != null) _send.interactable = desk.CanSend(now);
            }
            _reportResult.text = _preparing != null ? "Preparing a local preview…" :
                (desk.Sending || string.IsNullOrEmpty(_error) ? desk.DeliveryStatus : _error);
        }
    }
}
