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

    sealed class Toast
    {
        public PopupKind Kind { get; set; }
        public string Tag { get; set; }
        public string Title { get; set; }
        public string Text { get; set; }
        public string Image { get; set; }
        public string InputHint { get; set; }
        public List<ToastButton> Buttons { get; } = new List<ToastButton>();
        public Action<string, string> Activated { get; set; }
    }
}