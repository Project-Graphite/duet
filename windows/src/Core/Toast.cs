using System;
using System.Collections.Generic;

namespace Duet
{
    sealed class ToastButton
    {
        public string Id { get; set; }
        public string Label { get; set; }
        public bool SendsInput { get; set; }
    }

    enum ToastTone { News, Done, Asks }

    sealed class Toast
    {
        public PopupKind Kind { get; set; }
        public bool Always { get; set; }
        public ToastTone Tone { get; set; }
        public string Tag { get; set; }
        public string Title { get; set; }
        public string Text { get; set; }
        public string Image { get; set; }
        public string InputHint { get; set; }
        public bool Opens { get; set; } = true;
        public bool Lasts { get; set; }
        public bool Urgent { get; set; }
        public List<ToastButton> Buttons { get; } = new List<ToastButton>();
        public string[] Choices { get; set; } = new string[0];
        public Action<string, string> Activated { get; set; }
        public Action Closed { get; set; }
    }
}