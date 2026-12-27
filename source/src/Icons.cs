using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace TimeTracker
{
    /// <summary>
    /// Google's Material icons (Apache License 2.0, github.com/google/material-design-icons), kept as their SVG path data
    /// on the 24-unit grid and drawn filled at any size: the side rail, the Back button, the hero's chip. No icon font, no
    /// files. A new icon is one row in <see cref="Data"/> (copy the "d" of the icon's 24 px SVG).
    /// </summary>
    public static class Icons
    {
        static readonly Dictionary<string, string> Data = new Dictionary<string, string>
        {
            { "home", "M10 20v-6h4v6h5v-8h3L12 3 2 12h3v8z" },
            { "bar_chart", "M5 9.2h3V19H5zM10.6 5h2.8v14h-2.8zm5.6 8H19v6h-2.8z" },
            { "build", "M22.7 19l-9.1-9.1c.9-2.3.4-5-1.5-6.9-2-2-5-2.4-7.4-1.3L9 6 6 9 1.6 4.7C.4 7.1.9 10.1 2.9 12.1c1.9 1.9 4.6 2.4 6.9 1.5l9.1 9.1c.4.4 1 .4 1.4 0l2.3-2.3c.5-.4.5-1.1.1-1.4z" },
            { "trophy", "M19 5h-2V3H7v2H5c-1.1 0-2 .9-2 2v1c0 2.55 1.92 4.63 4.39 4.94.63 1.5 1.98 2.63 3.61 2.96V19H7v2h10v-2h-4v-3.1c1.63-.33 2.98-1.46 3.61-2.96C19.08 12.63 21 10.55 21 8V7c0-1.1-.9-2-2-2zM5 8V7h2v3.82C5.84 10.4 5 9.3 5 8zm14 0c0 1.3-.84 2.4-2 2.82V7h2v1z" },
            { "settings", "M19.14 12.94c.04-.3.06-.61.06-.94 0-.32-.02-.64-.07-.94l2.03-1.58a.49.49 0 0 0 .12-.61l-1.92-3.32a.488.488 0 0 0-.59-.22l-2.39.96c-.5-.38-1.03-.7-1.62-.94l-.36-2.54a.484.484 0 0 0-.48-.41h-3.84c-.24 0-.43.17-.47.41l-.36 2.54c-.59.24-1.13.57-1.62.94l-2.39-.96c-.22-.08-.47 0-.59.22L2.74 8.87c-.12.21-.08.47.12.61l2.03 1.58c-.05.3-.09.63-.09.94s.02.64.07.94l-2.03 1.58a.49.49 0 0 0-.12.61l1.92 3.32c.12.22.37.29.59.22l2.39-.96c.5.38 1.03.7 1.62.94l.36 2.54c.05.24.24.41.48.41h3.84c.24 0 .44-.17.47-.41l.36-2.54c.59-.24 1.13-.56 1.62-.94l2.39.96c.22.08.47 0 .59-.22l1.92-3.32c.12-.22.07-.47-.12-.61l-2.01-1.58zM12 15.6c-1.98 0-3.6-1.62-3.6-3.6s1.62-3.6 3.6-3.6 3.6 1.62 3.6 3.6-1.62 3.6-3.6 3.6z" },
            // the rail's outlined twins: an item that is not the one showing (NavRail: name + Outline)
            { "home_outline", "M12 5.69l5 4.5V18h-2v-6H9v6H7v-7.81l5-4.5M12 3L2 12h3v8h6v-6h2v6h6v-8h3L12 3z" },
            { "build_outline", "M22.61 18.99l-9.08-9.08c.93-2.34.45-5.1-1.44-7C9.79.61 6.21.4 3.66 2.26L7.5 6.11 6.08 7.52 2.25 3.69C.39 6.23.6 9.82 2.9 12.11c1.86 1.86 4.57 2.35 6.89 1.48l9.11 9.11c.39.39 1.02.39 1.41 0l2.3-2.3c.4-.38.4-1.01 0-1.41zm-3 1.6l-9.46-9.46c-.61.45-1.29.72-2 .82-1.36.2-2.79-.21-3.83-1.25C3.37 9.76 2.93 8.5 3 7.26l3.09 3.09 4.24-4.24-3.09-3.09c1.24-.07 2.49.37 3.44 1.31 1.08 1.08 1.49 2.57 1.24 3.96-.12.71-.42 1.37-.88 1.96l9.45 9.45-.88.89z" },
            { "trophy_outline", "M19 5h-2V3H7v2H5C3.9 5 3 5.9 3 7v1c0 2.55 1.92 4.63 4.39 4.94c.63 1.5 1.98 2.63 3.61 2.96V19H7v2h10v-2h-4v-3.1c1.63-.33 2.98-1.46 3.61-2.96C19.08 12.63 21 10.55 21 8V7C21 5.9 20.1 5 19 5zM5 8V7h2v3.82C5.84 10.4 5 9.3 5 8zM12 14c-1.65 0-3-1.35-3-3V5h6v6C15 12.65 13.65 14 12 14zM19 8c0 1.3-.84 2.4-2 2.82V7h2V8z" },
            { "settings_outline", "M19.43 12.98c.04-.32.07-.64.07-.98 0-.34-.03-.66-.07-.98l2.11-1.65c.19-.15.24-.42.12-.64l-2-3.46c-.09-.16-.26-.25-.44-.25-.06 0-.12.01-.17.03l-2.49 1c-.52-.4-1.08-.73-1.69-.98l-.38-2.65C14.46 2.18 14.25 2 14 2h-4c-.25 0-.46.18-.49.42l-.38 2.65c-.61.25-1.17.59-1.69.98l-2.49-1c-.06-.02-.12-.03-.18-.03-.17 0-.34.09-.43.25l-2 3.46c-.13.22-.07.49.12.64l2.11 1.65c-.04.32-.07.65-.07.98 0 .33.03.66.07.98l-2.11 1.65c-.19.15-.24.42-.12.64l2 3.46c.09.16.26.25.44.25.06 0 .12-.01.17-.03l2.49-1c.52.4 1.08.73 1.69.98l.38 2.65c.03.24.24.42.49.42h4c.25 0 .46-.18.49-.42l.38-2.65c.61-.25 1.17-.59 1.69-.98l2.49 1c.06.02.12.03.18.03.17 0 .34-.09.43-.25l2-3.46c.12-.22.07-.49-.12-.64l-2.11-1.65zm-1.98-1.71c.04.31.05.52.05.73 0 .21-.02.43-.05.73l-.14 1.13.89.7 1.08.84-.7 1.21-1.27-.51-1.04-.42-.9.68c-.43.32-.84.56-1.25.73l-1.06.43-.16 1.13-.2 1.35h-1.4l-.19-1.35-.16-1.13-1.06-.43c-.43-.18-.83-.41-1.23-.71l-.91-.7-1.06.43-1.27.51-.7-1.21 1.08-.84.89-.7-.14-1.13c-.03-.31-.05-.54-.05-.74s.02-.43.05-.73l.14-1.13-.89-.7-1.08-.84.7-1.21 1.27.51 1.04.42.9-.68c.43-.32.84-.56 1.25-.73l1.06-.43.16-1.13.2-1.35h1.39l.19 1.35.16 1.13 1.06.43c.43.18.83.41 1.23.71l.91.7 1.06-.43 1.27-.51.7 1.21-1.07.85-.89.7.14 1.13zM12 8c-2.21 0-4 1.79-4 4s1.79 4 4 4 4-1.79 4-4-1.79-4-4-4zm0 6c-1.1 0-2-.9-2-2s.9-2 2-2 2 .9 2 2-.9 2-2 2z" },
            { "upgrade", "M16 18v2H8v-2h8zM11 7.99V16h2V7.99h3L12 4 8 7.99h3z" },
            { "arrow_back", "M20 11H7.83l5.59-5.59L12 4l-8 8 8 8 1.41-1.41L7.83 13H20v-2z" },
            { "arrow_upward", "M4 12l1.41 1.41L11 7.83V20h2V7.83l5.58 5.59L20 12l-8-8-8 8z" },
            { "arrow_downward", "M20 12l-1.41-1.41L13 16.17V4h-2v12.17l-5.58-5.59L4 12l8 8 8-8z" },
            { "check", "M9 16.17 4.83 12l-1.42 1.41L9 19 21 7l-1.41-1.41z" },
            { "schedule", "M11.99 2C6.47 2 2 6.48 2 12s4.47 10 9.99 10C17.52 22 22 17.52 22 12S17.52 2 11.99 2zM12 20c-4.42 0-8-3.58-8-8s3.58-8 8-8 8 3.58 8 8-3.58 8-8 8zm.5-13H11v6l5.25 3.15.75-1.23-4.5-2.67z" },
            { "pause", "M6 19h4V5H6v14zm8-14v14h4V5h-4z" },
            // the setup's pages (SetupWizard.cs) and the welcome
            { "power_settings_new", "M13 3h-2v10h2V3zm4.83 2.17l-1.42 1.42C17.99 7.86 19 9.81 19 12c0 3.87-3.13 7-7 7s-7-3.13-7-7c0-2.19 1.01-4.14 2.58-5.42L6.17 5.17C4.23 6.82 3 9.26 3 12c0 4.97 4.03 9 9 9s9-4.03 9-9c0-2.74-1.23-5.18-3.17-6.83z" },
            { "error", "M12 2C6.48 2 2 6.48 2 12s4.48 10 10 10 10-4.48 10-10S17.52 2 12 2zm1 15h-2v-2h2v2zm0-4h-2V7h2v6z" },
            { "warning", "M1 21h22L12 2 1 21zm12-3h-2v-2h2v2zm0-4h-2v-4h2v4z" },
            { "delete", "M6 19c0 1.1.9 2 2 2h8c1.1 0 2-.9 2-2V7H6v12zM19 4h-3.5l-1-1h-5l-1 1H5v2h14V4z" },
            { "folder_open", "M20 6h-8l-2-2H4c-1.1 0-1.99.9-1.99 2L2 18c0 1.1.9 2 2 2h16c1.1 0 2-.9 2-2V8c0-1.1-.9-2-2-2zm0 12H4V8h16v10z" },
            { "history", "M13 3c-4.97 0-9 4.03-9 9H1l3.89 3.89.07.14L9 12H6c0-3.87 3.13-7 7-7s7 3.13 7 7-3.13 7-7 7c-1.93 0-3.68-.79-4.94-2.06l-1.42 1.42C8.27 19.99 10.51 21 13 21c4.97 0 9-4.03 9-9s-4.03-9-9-9zm-1 5v5l4.28 2.54.72-1.21-3.5-2.08V8H12z" },
            { "open_in_new", "M19 19H5V5h7V3H5c-1.11 0-2 .9-2 2v14c0 1.1.89 2 2 2h14c1.1 0 2-.9 2-2v-7h-2v7zM14 3v2h3.59l-9.83 9.83 1.41 1.41L19 6.41V10h2V3h-7z" },
            { "remove", "M19 13H5v-2h14v2z" },
            // the daily quests (CoreQuests.cs: Quest.Icon), and swapping one
            { "work", "M20 6h-4V4c0-1.11-.89-2-2-2h-4c-1.11 0-2 .89-2 2v2H4c-1.11 0-1.99.89-1.99 2L2 19c0 1.11.89 2 2 2h16c1.11 0 2-.89 2-2V8c0-1.11-.89-2-2-2zm-6 0h-4V4h4v2z" },
            { "hourglass", "M18 22l-.01-6L14 12l3.99-4.01L18 2H6v6l4 4-4 3.99V22h12zM8 7.5V4h8v3.5l-4 4-4-4z" },
            { "sunny", "M6.76 4.84l-1.8-1.79-1.41 1.41 1.79 1.79 1.42-1.41zM4 10.5H1v2h3v-2zm9-9.95h-2V3.5h2V.55zm7.45 3.91l-1.41-1.41-1.79 1.79 1.41 1.41 1.79-1.79zm-3.21 13.7l1.79 1.8 1.41-1.41-1.8-1.79-1.4 1.4zM20 10.5v2h3v-2h-3zm-8-5c-3.31 0-6 2.69-6 6s2.69 6 6 6 6-2.69 6-6-2.69-6-6-6zm-1 16.95h2V19.5h-2v2.95zm-7.45-3.91l1.41 1.41 1.79-1.8-1.41-1.41-1.79 1.8z" },
            { "gamepad", "M21.58 16.09l-1.09-7.66C20.21 6.46 18.52 5 16.53 5H7.47C5.48 5 3.79 6.46 3.51 8.43l-1.09 7.66C2.2 17.63 3.39 19 4.94 19c.68 0 1.32-.27 1.8-.75L9 16h6l2.25 2.25c.48.48 1.13.75 1.8.75 1.56 0 2.75-1.37 2.53-2.91zM11 11H9v2H8v-2H6v-1h2V8h1v2h2v1zm4-1c-.55 0-1-.45-1-1s.45-1 1-1 1 .45 1 1-.45 1-1 1zm2 3c-.55 0-1-.45-1-1s.45-1 1-1 1 .45 1 1-.45 1-1 1z" },
            { "apps", "M4 8h4V4H4v4zm6 12h4v-4h-4v4zm-6 0h4v-4H4v4zm0-6h4v-4H4v4zm6 0h4v-4h-4v4zm6-10v4h4V4h-4zm-6 4h4V4h-4v4zm6 6h4v-4h-4v4zm0 6h4v-4h-4v4z" },
            { "public", "M12 2C6.48 2 2 6.48 2 12s4.48 10 10 10 10-4.48 10-10S17.52 2 12 2zm-1 17.93c-3.95-.49-7-3.85-7-7.93 0-.62.08-1.21.21-1.79L9 15v1c0 1.1.9 2 2 2v1.93zm6.9-2.54c-.26-.81-1-1.39-1.9-1.39h-1v-3c0-.55-.45-1-1-1H8v-2h2c.55 0 1-.45 1-1V7h2c1.1 0 2-.9 2-2v-.41c2.93 1.19 5 4.06 5 7.41 0 2.08-.8 3.97-2.1 5.39z" },
            { "category", "M12 2l-5.5 9h11L12 2zm5.5 11c-2.49 0-4.5 2.01-4.5 4.5s2.01 4.5 4.5 4.5 4.5-2.01 4.5-4.5-2.01-4.5-4.5-4.5zM3 21.5h8v-8H3v8z" },
            { "timer", "M15 1H9v2h6V1zm-4 13h2V8h-2v6zm8.03-6.61l1.42-1.42c-.43-.51-.9-.99-1.41-1.41l-1.42 1.42C16.07 4.74 14.12 4 12 4c-4.97 0-9 4.03-9 9s4.02 9 9 9 9-4.03 9-9c0-2.12-.74-4.07-1.97-5.61zM12 20c-3.87 0-7-3.13-7-7s3.13-7 7-7 7 3.13 7 7-3.13 7-7 7z" },
            { "alarm", "M22 5.72l-4.6-3.86-1.29 1.53 4.6 3.86L22 5.72zM7.88 3.39L6.6 1.86 2 5.71l1.29 1.53 4.59-3.85zM12.5 8H11v6l4.75 2.85.75-1.23-4-2.37V8zM12 4c-4.97 0-9 4.03-9 9s4.02 9 9 9c4.97 0 9-4.03 9-9s-4.03-9-9-9zm0 16c-3.87 0-7-3.13-7-7s3.13-7 7-7 7 3.13 7 7-3.13 7-7 7z" },
            { "coffee", "M20 3H4v10c0 2.21 1.79 4 4 4h6c2.21 0 4-1.79 4-4v-3h2c1.11 0 2-.89 2-2V5c0-1.11-.89-2-2-2zm0 5h-2V5h2v3zM4 19h16v2H4z" },
            { "self_improvement", "M12 6c1.1 0 2-.9 2-2s-.9-2-2-2-2 .9-2 2 .9 2 2 2zm9 7v-2c-2.24 0-4.16-.96-5.6-2.68l-1.34-1.6c-.38-.46-.94-.72-1.53-.72h-1.05c-.59 0-1.15.26-1.53.72l-1.34 1.6C7.16 10.04 5.24 11 3 11v2c2.77 0 5.19-1.17 7-3.25V12l-3.88 1.55c-.67.27-1.12.93-1.12 1.66C5 16.2 5.8 17 6.79 17H9v-.5c0-1.38 1.12-2.5 2.5-2.5h3c.28 0 .5.22.5.5s-.22.5-.5.5h-3c-.83 0-1.5.67-1.5 1.5v.5h7.21c.99 0 1.79-.8 1.79-1.79 0-.73-.45-1.39-1.12-1.66L14 12V9.75c1.81 2.08 4.23 3.25 7 3.25z" },
            { "keyboard", "M20 5H4c-1.1 0-1.99.9-1.99 2L2 17c0 1.1.9 2 2 2h16c1.1 0 2-.9 2-2V7c0-1.1-.9-2-2-2zm-9 3h2v2h-2V8zm0 3h2v2h-2v-2zM8 8h2v2H8V8zm0 3h2v2H8v-2zm-1 2H5v-2h2v2zm0-3H5V8h2v2zm9 7H8v-2h8v2zm0-4h-2v-2h2v2zm0-3h-2V8h2v2zm3 3h-2v-2h2v2zm0-3h-2V8h2v2z" },
            // pages with nothing in them yet (SimpleList.EmptyIcon)
            { "search", "M15.5 14h-.79l-.28-.27C15.41 12.59 16 11.11 16 9.5 16 5.91 13.09 3 9.5 3S3 5.91 3 9.5 5.91 16 9.5 16c1.61 0 3.09-.59 4.23-1.57l.27.28v.79l5 4.99L20.49 19l-4.99-5zm-6 0C7.01 14 5 11.99 5 9.5S7.01 5 9.5 5 14 7.01 14 9.5 11.99 14 9.5 14z" },
            { "desktop_windows", "M21 2H3c-1.1 0-2 .9-2 2v12c0 1.1.9 2 2 2h7v2H8v2h8v-2h-2v-2h7c1.1 0 2-.9 2-2V4c0-1.1-.9-2-2-2zm0 14H3V4h18v12z" },
            { "call", "M6.62 10.79c1.44 2.83 3.76 5.14 6.59 6.59l2.2-2.2c.27-.27.67-.36 1.02-.24 1.12.37 2.33.57 3.57.57.55 0 1 .45 1 1V20c0 .55-.45 1-1 1-9.39 0-17-7.61-17-17 0-.55.45-1 1-1h3.5c.55 0 1 .45 1 1 0 1.25.2 2.45.57 3.57.11.35.03.74-.25 1.02l-2.2 2.2z" },
            // level rewards (GameRewards.cs): what a level unlocks, and that it is still locked
            { "lock", "M18 8h-1V6c0-2.76-2.24-5-5-5S7 3.24 7 6v2H6c-1.1 0-2 .9-2 2v10c0 1.1.9 2 2 2h12c1.1 0 2-.9 2-2V10c0-1.1-.9-2-2-2zm-6 9c-1.1 0-2-.9-2-2s.9-2 2-2 2 .9 2 2-.9 2-2 2zm3.1-9H8.9V6c0-1.71 1.39-3.1 3.1-3.1 1.71 0 3.1 1.39 3.1 3.1v2z" },
            { "palette", "M12 3c-4.97 0-9 4.03-9 9s4.03 9 9 9c.83 0 1.5-.67 1.5-1.5 0-.39-.15-.74-.39-1.01-.23-.26-.38-.61-.38-.99 0-.83.67-1.5 1.5-1.5H16c2.76 0 5-2.24 5-5 0-4.42-4.03-8-9-8zm-5.5 9c-.83 0-1.5-.67-1.5-1.5S5.67 9 6.5 9 8 9.67 8 10.5 7.33 12 6.5 12zm3-4C8.67 8 8 7.33 8 6.5S8.67 5 9.5 5s1.5.67 1.5 1.5S10.33 8 9.5 8zm5 0c-.83 0-1.5-.67-1.5-1.5S13.67 5 14.5 5s1.5.67 1.5 1.5S15.33 8 14.5 8zm3 4c-.83 0-1.5-.67-1.5-1.5S16.67 9 17.5 9s1.5.67 1.5 1.5-.67 1.5-1.5 1.5z" },
            { "celebration", "M2 22l14-5-9-9zM14.53 12.53l5.59-5.59c.49-.49 1.28-.49 1.77 0l.59.59 1.06-1.06-.59-.59c-1.07-1.07-2.82-1.07-3.89 0l-5.59 5.59 1.06 1.06zM10.06 6.88l-.59.59 1.06 1.06.59-.59c1.07-1.07 1.07-2.82 0-3.89l-.59-.59-1.06 1.07.59.59c.48.48.48 1.28 0 1.76zM17.06 11.88l-1.59 1.59 1.06 1.06 1.59-1.59c.49-.49 1.28-.49 1.77 0l1.61 1.61 1.06-1.06-1.61-1.61c-1.08-1.07-2.82-1.07-3.89 0zM15.06 5.88l-3.59 3.59 1.06 1.06 3.59-3.59c1.07-1.07 1.07-2.82 0-3.89l-1.59-1.59-1.06 1.06 1.59 1.59c.48.49.48 1.29 0 1.77z" },
            { "filter_frames", "M20 4h-4l-4-4-4 4H4c-1.1 0-2 .9-2 2v14c0 1.1.9 2 2 2h16c1.1 0 2-.9 2-2V6c0-1.1-.9-2-2-2zm0 16H4V6h4.52l3.52-3.5L15.52 6H20v14zM18 8H6v10h12z" },
            { "sell", "M21.41 11.58l-9-9C12.05 2.22 11.55 2 11 2H4c-1.1 0-2 .9-2 2v7c0 .55.22 1.05.59 1.42l9 9c.36.36.86.58 1.41.58.55 0 1.05-.22 1.41-.59l7-7c.37-.36.59-.86.59-1.41 0-.55-.23-1.06-.59-1.42zM5.5 7C4.67 7 4 6.33 4 5.5S4.67 4 5.5 4 7 4.67 7 5.5 6.33 7 5.5 7z" },
            { "bolt", "M11 21h-1l1-7H7.5c-.58 0-.57-.32-.38-.66.19-.34.05-.08.07-.12C8.48 10.94 10.42 7.54 13 3h1l-1 7h3.5c.49 0 .56.33.47.51l-.07.15C12.96 17.55 11 21 11 21z" },
            // the setup's rows, beside its other outlined icons
            { "delete_outline", "M6 19c0 1.1.9 2 2 2h8c1.1 0 2-.9 2-2V7H6v12zM8 9h8v10H8V9zm7.5-5l-1-1h-5l-1 1H5v2h14V4z" }
        };

        static readonly Dictionary<string, GraphicsPath> Parsed = new Dictionary<string, GraphicsPath>();

        /// <summary>Whether there is an icon of this name.</summary>
        public static bool Has(string name) { return name != null && Data.ContainsKey(name); }

        /// <summary>Fill the icon into a square of <paramref name="size"/> pixels at (x, y). Unknown names draw nothing.</summary>
        public static void Draw(Graphics g, string name, float x, float y, float size, Color color)
        {
            GraphicsPath p = PathOf(name);
            if (p == null || size <= 0) return;
            SmoothingMode sm = g.SmoothingMode; PixelOffsetMode po = g.PixelOffsetMode;
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.Half;
            using (var copy = (GraphicsPath)p.Clone())
            using (var m = new Matrix())
            using (var br = new SolidBrush(color))
            {
                m.Translate(x, y);
                m.Scale(size / 24f, size / 24f);
                copy.Transform(m);
                g.FillPath(br, copy);
            }
            g.SmoothingMode = sm; g.PixelOffsetMode = po;
        }

        /// <summary>The icon centred on (cx, cy).</summary>
        public static void DrawCentred(Graphics g, string name, float cx, float cy, float size, Color color)
        {
            Draw(g, name, cx - size / 2f, cy - size / 2f, size, color);
        }

        static GraphicsPath PathOf(string name)
        {
            string d;
            if (name == null || !Data.TryGetValue(name, out d)) return null;
            lock (Parsed)
            {
                GraphicsPath p;
                if (!Parsed.TryGetValue(name, out p)) { p = Parse(d); Parsed[name] = p; }
                return p;
            }
        }

        /// <summary>SVG path data to a GraphicsPath (M L H V C S Q T A Z, upper and lower case; arcs without rotation,
        /// which is all the Material icons use). Filled by the non-zero rule, as SVG does.</summary>
        public static GraphicsPath Parse(string d)
        {
            var path = new GraphicsPath(FillMode.Winding);
            var nums = new List<float>();
            float cx = 0, cy = 0, sx = 0, sy = 0, lcx = 0, lcy = 0;   // current point, subpath start, last control point
            char last = ' ';
            int i = 0;
            while (i < d.Length)
            {
                char c = d[i];
                if (char.IsWhiteSpace(c) || c == ',') { i++; continue; }
                if (!char.IsLetter(c)) { i++; continue; }
                i++;
                nums.Clear();
                while (true)
                {
                    float v;
                    int n = Number(d, i, out v);
                    if (n == 0) break;
                    nums.Add(v);
                    i += n;
                }
                bool rel = char.IsLower(c);
                char cmd = char.ToUpperInvariant(c);
                int k = 0;
                if (cmd == 'Z') { path.CloseFigure(); cx = sx; cy = sy; last = 'Z'; continue; }
                do
                {
                    float ox = rel ? cx : 0, oy = rel ? cy : 0;
                    switch (cmd)
                    {
                        case 'M':
                            if (k + 1 >= nums.Count) { k = nums.Count; break; }
                            cx = ox + nums[k]; cy = oy + nums[k + 1]; k += 2;
                            if (k == 2) { path.StartFigure(); sx = cx; sy = cy; }
                            else path.AddLine(cx, cy, cx, cy);
                            cmd = 'L';   // more pairs after a move are lines
                            continue;
                        case 'L':
                            if (k + 1 >= nums.Count) { k = nums.Count; break; }
                            { float nx = ox + nums[k], ny = oy + nums[k + 1]; path.AddLine(cx, cy, nx, ny); cx = nx; cy = ny; k += 2; }
                            break;
                        case 'H':
                            { float nx = (rel ? cx : 0) + nums[k]; path.AddLine(cx, cy, nx, cy); cx = nx; k += 1; }
                            break;
                        case 'V':
                            { float ny = (rel ? cy : 0) + nums[k]; path.AddLine(cx, cy, cx, ny); cy = ny; k += 1; }
                            break;
                        case 'C':
                            if (k + 5 >= nums.Count) { k = nums.Count; break; }
                            {
                                float x1 = ox + nums[k], y1 = oy + nums[k + 1], x2 = ox + nums[k + 2], y2 = oy + nums[k + 3], x = ox + nums[k + 4], y = oy + nums[k + 5];
                                path.AddBezier(cx, cy, x1, y1, x2, y2, x, y);
                                lcx = x2; lcy = y2; cx = x; cy = y; k += 6;
                            }
                            break;
                        case 'S':
                            if (k + 3 >= nums.Count) { k = nums.Count; break; }
                            {
                                bool smooth = last == 'C' || last == 'S';
                                float x1 = smooth ? 2 * cx - lcx : cx, y1 = smooth ? 2 * cy - lcy : cy;
                                float x2 = ox + nums[k], y2 = oy + nums[k + 1], x = ox + nums[k + 2], y = oy + nums[k + 3];
                                path.AddBezier(cx, cy, x1, y1, x2, y2, x, y);
                                lcx = x2; lcy = y2; cx = x; cy = y; k += 4;
                            }
                            break;
                        case 'Q':
                            if (k + 3 >= nums.Count) { k = nums.Count; break; }
                            {
                                float qx = ox + nums[k], qy = oy + nums[k + 1], x = ox + nums[k + 2], y = oy + nums[k + 3];
                                path.AddBezier(cx, cy, cx + 2f / 3f * (qx - cx), cy + 2f / 3f * (qy - cy), x + 2f / 3f * (qx - x), y + 2f / 3f * (qy - y), x, y);
                                lcx = qx; lcy = qy; cx = x; cy = y; k += 4;
                            }
                            break;
                        case 'T':
                            if (k + 1 >= nums.Count) { k = nums.Count; break; }
                            {
                                bool smooth = last == 'Q' || last == 'T';
                                float qx = smooth ? 2 * cx - lcx : cx, qy = smooth ? 2 * cy - lcy : cy, x = ox + nums[k], y = oy + nums[k + 1];
                                path.AddBezier(cx, cy, cx + 2f / 3f * (qx - cx), cy + 2f / 3f * (qy - cy), x + 2f / 3f * (qx - x), y + 2f / 3f * (qy - y), x, y);
                                lcx = qx; lcy = qy; cx = x; cy = y; k += 2;
                            }
                            break;
                        case 'A':
                            if (k + 6 >= nums.Count) { k = nums.Count; break; }
                            {
                                float x = ox + nums[k + 5], y = oy + nums[k + 6];
                                Arc(path, cx, cy, nums[k], nums[k + 1], nums[k + 3] != 0, nums[k + 4] != 0, x, y);
                                cx = x; cy = y; k += 7;
                            }
                            break;
                        default:
                            k = nums.Count;
                            break;
                    }
                    last = cmd;
                } while (k < nums.Count);
                last = cmd;
            }
            return path;
        }

        /// <summary>An SVG arc from (x1, y1) to (x2, y2), its ellipse unrotated (SVG spec, appendix F.6.5).</summary>
        static void Arc(GraphicsPath path, float x1, float y1, float rx, float ry, bool large, bool sweep, float x2, float y2)
        {
            rx = Math.Abs(rx); ry = Math.Abs(ry);
            if (rx < 1e-4f || ry < 1e-4f || (x1 == x2 && y1 == y2)) { path.AddLine(x1, y1, x2, y2); return; }
            double dx = (x1 - x2) / 2.0, dy = (y1 - y2) / 2.0;
            double lambda = dx * dx / (rx * rx) + dy * dy / (ry * ry);
            if (lambda > 1) { rx *= (float)Math.Sqrt(lambda); ry *= (float)Math.Sqrt(lambda); }
            double num = rx * rx * ry * ry - rx * rx * dy * dy - ry * ry * dx * dx, den = rx * rx * dy * dy + ry * ry * dx * dx;
            double coef = den <= 0 ? 0 : Math.Sqrt(Math.Max(0, num / den)) * (large == sweep ? -1 : 1);
            double cxp = coef * rx * dy / ry, cyp = -coef * ry * dx / rx;
            double ccx = cxp + (x1 + x2) / 2.0, ccy = cyp + (y1 + y2) / 2.0;
            double a1 = Math.Atan2((dy - cyp) / ry, (dx - cxp) / rx), a2 = Math.Atan2((-dy - cyp) / ry, (-dx - cxp) / rx);
            double delta = a2 - a1;
            if (sweep && delta < 0) delta += 2 * Math.PI;
            else if (!sweep && delta > 0) delta -= 2 * Math.PI;
            path.AddArc((float)(ccx - rx), (float)(ccy - ry), 2 * rx, 2 * ry, (float)(a1 * 180 / Math.PI), (float)(delta * 180 / Math.PI));
        }

        /// <summary>One number of path data at <paramref name="at"/> (after any separators): its length in characters, 0 when
        /// none starts there. ".5.5" is two numbers, as are "1-2" and "1e-2.5" (SVG's compact forms).</summary>
        static int Number(string d, int at, out float value)
        {
            value = 0;
            int i = at;
            while (i < d.Length && (char.IsWhiteSpace(d[i]) || d[i] == ',')) i++;
            int start = i;
            if (i < d.Length && (d[i] == '-' || d[i] == '+')) i++;
            bool digits = false, dot = false;
            while (i < d.Length)
            {
                char c = d[i];
                if (c >= '0' && c <= '9') { digits = true; i++; }
                else if (c == '.' && !dot) { dot = true; i++; }
                else break;
            }
            if (!digits) return 0;
            if (i < d.Length && (d[i] == 'e' || d[i] == 'E'))
            {
                int j = i + 1;
                if (j < d.Length && (d[j] == '-' || d[j] == '+')) j++;
                if (j < d.Length && d[j] >= '0' && d[j] <= '9') { i = j; while (i < d.Length && d[i] >= '0' && d[i] <= '9') i++; }
            }
            value = float.Parse(d.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture);
            return i - at;
        }
    }
}
