using UnityEngine;

namespace Overwatch.Game
{
    internal sealed partial class RadioSettingsPage
    {
        string _advancedSection = RadioSettingsModel.Sections[0];

        void BuildAdvanced()
        {
            var panel = TutorialStack("Advanced settings", _rows);
            Image(panel, new Color(.08f,.105f,.12f));
            TutorialText(panel, "Advanced settings", 22, TextColor);
            TutorialText(panel, "Changing radio or speech options can silence replies. Reset a section to restore its defaults, then select Apply.", 16, Dim);
            RectTransform row = null;
            int index = 0;
            foreach (var section in RadioSettingsModel.Sections)
            {
                if (index++ % 4 == 0) row = TutorialButtonRow(panel);
                Button(row, section, () => { _advancedSection = section; Build(); }, section == _advancedSection);
            }
            var header = TutorialButtonRow(panel);
            Label(header, _advancedSection, 19, Accent).alignment = TMPro.TextAlignmentOptions.Left;
            Button(header, "Reset this section", () =>
            {
                _model.ResetSection(_advancedSection);
                Build();
                _notice.text = "Defaults staged for " + _advancedSection + ". Select Apply to save or Cancel changes to undo.";
            });
            foreach (var item in _model.Items)
                if (item.Group == "Advanced/" + _advancedSection) Row(item);
        }
    }
}
