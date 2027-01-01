using System;
using System.Collections.ObjectModel;
using System.Windows.Threading;

namespace GalleryAssistant.Services
{
    public enum LogLevel
    {
        Info,
        Success,
        Warning,
        Error
    }

    public sealed class LogEntry
    {
        public DateTime Time { get; set; }
        public LogLevel Level { get; set; }
        public string Message { get; set; }
        public string TimeText { get { return Time.ToString("HH:mm:ss"); } }
        public string Prefix
        {
            get
            {
                switch (Level)
                {
                    case LogLevel.Success: return "成功";
                    case LogLevel.Warning: return "警告";
                    case LogLevel.Error: return "错误";
                    default: return "信息";
                }
            }
        }
    }

    public sealed class LogService
    {
        private const int MaxEntries = 2000;
        private readonly Dispatcher _dispatcher;

        public LogService(Dispatcher dispatcher)
        {
            _dispatcher = dispatcher;
            Entries = new ObservableCollection<LogEntry>();
        }

        public ObservableCollection<LogEntry> Entries { get; private set; }

        public void Info(string message) { Add(LogLevel.Info, message); }
        public void Success(string message) { Add(LogLevel.Success, message); }
        public void Warning(string message) { Add(LogLevel.Warning, message); }
        public void Error(string message) { Add(LogLevel.Error, message); }

        public void Add(LogLevel level, string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            if (_dispatcher != null && !_dispatcher.CheckAccess())
            {
                _dispatcher.BeginInvoke(new Action(() => AddOnUi(level, message)));
                return;
            }
            AddOnUi(level, message);
        }

        private void AddOnUi(LogLevel level, string message)
        {
            Entries.Add(new LogEntry { Time = DateTime.Now, Level = level, Message = message });
            while (Entries.Count > MaxEntries) Entries.RemoveAt(0);
        }
    }
}
