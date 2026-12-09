using System;
using System.Runtime.InteropServices;
using System.Security;
using System.Windows.Threading;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace Duet
{
    static class Toasts
    {
        public const string AppId = "ProjectGraphite.Duet";

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

        public static void Identify() => SetCurrentProcessExplicitAppUserModelID(AppId);

        static string Escape(string text) => SecurityElement.Escape(text ?? "");

        static string Xml(Toast toast)
        {
            var actions = "";
            if (toast.InputHint != null) actions += "<input id='input' type='text' placeHolderContent='" + Escape(toast.InputHint) + "'/>";
            foreach (var button in toast.Buttons)
                actions += "<action content='" + Escape(button.Label) + "' arguments='" + Escape(button.Id) + "'" + (button.SendsInput ? " hint-inputId='input'" : "") + "/>";
            return "<toast launch='open'><visual><binding template='ToastGeneric'><text>" + Escape(toast.Title) + "</text><text>" + Escape(toast.Text) + "</text>"
                + (toast.Image == null ? "" : "<image placement='appLogoOverride' src='" + Escape(new Uri(toast.Image).AbsoluteUri) + "'/>")
                + "</binding></visual>" + (actions.Length == 0 ? "" : "<actions>" + actions + "</actions>") + "</toast>";
        }

        public static bool Show(Toast toast, Dispatcher dispatcher)
        {
            try
            {
                var notifier = ToastNotificationManager.CreateToastNotifier(AppId);
                if (notifier.Setting != NotificationSetting.Enabled) return false;
                var document = new XmlDocument();
                document.LoadXml(Xml(toast));
                var notification = new ToastNotification(document) { Group = "duet" };
                if (toast.Tag != null) notification.Tag = toast.Tag.Length > 64 ? toast.Tag.Substring(0, 64) : toast.Tag;
                notification.Activated += (s, e) =>
                {
                    var activated = e as ToastActivatedEventArgs;
                    var input = activated?.UserInput != null && activated.UserInput.TryGetValue("input", out var value) ? value as string : null;
                    dispatcher.BeginInvoke(new Action(() => toast.Activated?.Invoke(activated?.Arguments ?? "open", input)));
                };
                notifier.Show(notification);
                return true;
            }
            catch (Exception error) when (error is COMException || error is ArgumentException || error is UnauthorizedAccessException || error.HResult == unchecked((int)0x80070490))
            {
                Log.Write("toast: " + Log.Describe(error));
                return false;
            }
        }
    }
}
