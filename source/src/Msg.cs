using System;
using System.Windows.Forms;

namespace TimeTracker
{
    /// <summary>Every message box of the app goes through here, so the tests can read and answer them: a real one would
    /// wait for a click for ever, and plays Windows' sound even on a desktop nobody sees.</summary>
    public static class Msg
    {
        /// <summary>For tests: gets the text, the buttons and which one is the default, and gives the answer. Null: show it.</summary>
        public static Func<string, MessageBoxButtons, MessageBoxDefaultButton, DialogResult> Answer;

        public static DialogResult Show(IWin32Window owner, string text, string title, MessageBoxButtons buttons = MessageBoxButtons.OK,
                                        MessageBoxIcon icon = MessageBoxIcon.None, MessageBoxDefaultButton standard = MessageBoxDefaultButton.Button1)
        {
            if (Answer != null) return Answer(text, buttons, standard);
            return MessageBox.Show(owner, text, title, buttons, icon, standard);
        }
    }
}
