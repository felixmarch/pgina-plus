using System;
using System.IO;

using log4net;
using log4net.Appender;
using log4net.Core;
using log4net.Repository.Hierarchy;

namespace pGina.Shared.Logging
{
    /// <summary>
    /// Optional size based rotation of the main log file (global setting "LogRotation").
    ///
    /// The "bigfile" appender of log4net.config is wrapped at runtime; log4net.config
    /// itself is not changed.  Rotated files are named &lt;name&gt;.1.txt (newest),
    /// &lt;name&gt;.2.txt, ... so that the uninstaller removes them with the other logs.
    /// </summary>
    public static class LogRotation
    {
        public const int DefaultMaxSizeMB = 10;
        public const int DefaultMaxFiles = 5;

        private static RotatingAppender m_appender = null;

        /// <summary>
        /// Path of the active log file if rotation is on, otherwise null.
        /// </summary>
        internal static string CurrentFile
        {
            get { return m_appender == null ? null : m_appender.File; }
        }

        /// <summary>
        /// Enables rotation if configured.  Never throws.
        /// </summary>
        public static void ApplyFromSettings()
        {
            ILog logger = LogManager.GetLogger("LogRotation");
            try
            {
                dynamic settings = new pGina.Shared.Settings.pGinaDynamicSettings();
                bool enabled = settings.GetSetting("LogRotation", false);
                if (!enabled || m_appender != null)
                    return;

                int sizeMB = Math.Max(1, Math.Min(10240, (int)settings.GetSetting("LogRotationMaxSizeMB", DefaultMaxSizeMB)));
                int files = Math.Max(1, Math.Min(100, (int)settings.GetSetting("LogRotationMaxFiles", DefaultMaxFiles)));

                if (Enable((long)sizeMB * 1024 * 1024, files))
                    logger.InfoFormat("Log rotation enabled: {0} MB per file, {1} old file(s) kept.", sizeMB, files);
            }
            catch (Exception e)
            {
                logger.ErrorFormat("Unable to enable log rotation: {0}", e.Message);
            }
        }

        internal static bool Enable(long maxBytes, int files)
        {
            Hierarchy hierarchy = LogManager.GetRepository() as Hierarchy;
            if (hierarchy == null || !Wrap(hierarchy, maxBytes, files))
                return false;

            // log4net reloads log4net.config when it is edited
            hierarchy.ConfigurationChanged += delegate
            {
                try { Wrap(hierarchy, maxBytes, files); }
                catch { }
            };
            return true;
        }

        private static bool Wrap(Hierarchy hierarchy, long maxBytes, int files)
        {
            ILog logger = LogManager.GetLogger("LogRotation");
            m_appender = null;

            // AppenderCollection.ToArray() returns an empty array in log4net 1.2.10
            FileAppender appender = hierarchy.Root.GetAppender("bigfile") as FileAppender;
            if (appender == null)
            {
                logger.Warn("Log rotation is enabled, but log4net.config has no file appender \"bigfile\".");
                return false;
            }
            if (appender.GetType() != typeof(FileAppender) || !(appender.LockingModel is FileAppender.MinimalLock))
            {
                logger.Warn("Log rotation is enabled, but the \"bigfile\" appender in log4net.config was customized; it is left unchanged.");
                return false;
            }

            RotatingAppender rotating = new RotatingAppender(appender, maxBytes, files);
            rotating.Name = appender.Name;
            rotating.ActivateOptions();
            hierarchy.Root.AddAppender(rotating);
            hierarchy.Root.RemoveAppender(appender);
            m_appender = rotating;
            return true;
        }

        /// <summary>
        /// Name of the rotated file number index (1 = newest).
        /// </summary>
        public static string RotatedName(string file, int index)
        {
            string dir = Path.GetDirectoryName(file) ?? "";
            return Path.Combine(dir, string.Format("{0}.{1}{2}", Path.GetFileNameWithoutExtension(file), index, Path.GetExtension(file)));
        }

        /// <summary>
        /// Moves file to &lt;name&gt;.1.ext, shifts the older files and deletes the oldest.
        /// </summary>
        public static void Rotate(string file, int maxFiles)
        {
            // fail before touching the old files if the current file is in use
            using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None)) { }

            for (int i = maxFiles; i <= maxFiles + 100; i++)
            {
                string old = RotatedName(file, i);
                if (File.Exists(old))
                    File.Delete(old);
                else if (i > maxFiles)
                    break;
            }
            for (int i = maxFiles - 1; i >= 1; i--)
            {
                string from = RotatedName(file, i);
                if (File.Exists(from))
                    File.Move(from, RotatedName(file, i + 1));
            }
            File.Move(file, RotatedName(file, 1));
        }

        private class RotatingAppender : AppenderSkeleton
        {
            private readonly FileAppender m_inner;
            private readonly long m_maxBytes;
            private readonly int m_maxFiles;
            private int m_countdown = 0;

            public RotatingAppender(FileAppender inner, long maxBytes, int maxFiles)
            {
                m_inner = inner;
                m_maxBytes = maxBytes;
                m_maxFiles = maxFiles;
            }

            public string File
            {
                get { return m_inner.File; }
            }

            protected override bool RequiresLayout
            {
                get { return false; }
            }

            // AppenderSkeleton serializes the calls to Append
            protected override void Append(LoggingEvent loggingEvent)
            {
                if (m_countdown-- <= 0)
                {
                    m_countdown = 50;
                    try
                    {
                        FileInfo info = new FileInfo(m_inner.File);
                        if (info.Exists && info.Length >= m_maxBytes)
                            Rotate(m_inner.File, m_maxFiles);
                    }
                    catch
                    {
                        // the file may be open in another program: try again later
                        m_countdown = 1000;
                    }
                }
                m_inner.DoAppend(loggingEvent);
            }

            protected override void OnClose()
            {
                m_inner.Close();
                base.OnClose();
            }
        }
    }
}
