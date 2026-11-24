using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using ContentTypeTextNet.Pe.Bridge.Models.Data;
using ContentTypeTextNet.Pe.Library.Database;
using ContentTypeTextNet.Pe.Main.Models.Applications;
using ContentTypeTextNet.Pe.Main.Models.Applications.Database;
using ContentTypeTextNet.Pe.Main.Models.Data;
using ContentTypeTextNet.Pe.Main.Models.Database;
using ContentTypeTextNet.Pe.Main.Models.Database.Dao.Entity;
using ContentTypeTextNet.Pe.Main.Models.Element.Font;
using ContentTypeTextNet.Pe.Main.Models.Logic;
using ContentTypeTextNet.Pe.Main.Models.Manager;
using Microsoft.Extensions.Logging;

namespace ContentTypeTextNet.Pe.Main.Models.Element.StandardInputOutput
{
    public class StandardInputOutputElement: ElementBase, IViewShowStarter, IViewCloseReceiver
    {
        #region variable

        private bool _isVisible;
        private bool _preparedReceive;
        private bool _processExited;

        #endregion

        public StandardInputOutputElement(string captionName, Process process, IScreen screen, IMainDatabaseBarrier mainDatabaseBarrier, IDatabaseStatementLoader databaseStatementLoader, IDatabaseCommonStatusFactory databaseCommonStatusFactory, IOrderManager orderManager, ILoggerFactory loggerFactory)
            : base(loggerFactory)
        {
            if(!process.EnableRaisingEvents) {
                throw new ArgumentException(null, $"{nameof(process)}.{process.EnableRaisingEvents}");
            }

            CaptionName = captionName;
            Process = process;
            Screen = screen;
            MainDatabaseBarrier = mainDatabaseBarrier;
            DatabaseStatementLoader = databaseStatementLoader;
            DatabaseCommonStatusFactory = databaseCommonStatusFactory;
            OrderManager = orderManager;

            Process.Exited += Process_Exited;
        }

        #region property

        public string CaptionName { get; }
        public Process Process { get; }
        private IScreen Screen { get; }
        private IMainDatabaseBarrier MainDatabaseBarrier { get; }
        private IDatabaseStatementLoader DatabaseStatementLoader { get; }
        private IDatabaseCommonStatusFactory DatabaseCommonStatusFactory { get; }
        private IOrderManager OrderManager { get; }

        public StreamReceiver? OutputStreamReceiver { get; private set; }
        public StreamReceiver? ErrorStreamReceiver { get; private set; }

        bool ViewCreated { get; set; }

        public bool IsVisible
        {
            get => this._isVisible;
            private set => SetProperty(ref this._isVisible, value);
        }

        public bool PreparedReceive
        {
            get => this._preparedReceive;
            private set => SetProperty(ref this._preparedReceive, value);
        }

        public bool ProcessExited
        {
            get => this._processExited;
            private set => SetProperty(ref this._processExited, value);
        }

        public FontElement? Font { get; private set; }
        public Color OutputForegroundColor { get; private set; }
        public Color OutputBackgroundColor { get; private set; }
        public Color ErrorForegroundColor { get; private set; }
        public Color ErrorBackgroundColor { get; private set; }

        public bool IsTopmost { get; set; }

        #endregion

        #region function

        public void PreparateReceiver()
        {
            ThrowIfDisposed();

            if(Process.HasExited) {
                Logger.LogWarning("既に終了したプロセス: id = {Id}, exit code = {ExitCode}, exit time = {ExitTime}", Process.Id, Process.ExitCode, Process.ExitTime);
                return;
            }

            OutputStreamReceiver = new StreamReceiver(Process.StandardOutput, LoggerFactory);
            ErrorStreamReceiver = new StreamReceiver(Process.StandardError, LoggerFactory);
            //ProcessStandardOutputReceiver = new ProcessStandardOutputReceiver(Process, LoggerFactory);

            PreparedReceive = true;
        }

        public void RunReceiver()
        {
            Debug.Assert(PreparedReceive);
            ThrowIfDisposed();

            OutputStreamReceiver!.StartReceive();
            ErrorStreamReceiver!.StartReceive();
            //ProcessStandardOutputReceiver!.StartReceive();
        }

        public void Kill()
        {
            ThrowIfDisposed();

            if(Process.HasExited) {
                Logger.LogWarning("既に終了したプロセス: id = {Id}, name = {ProcessName}, exit coe = {ExitCode}, exit time = {ExitTime}", Process.Id, Process.ProcessName, Process.ExitCode, Process.ExitTime);
                return;
            }

            Process.Kill();
        }

        public void SendInputValue(string value)
        {
            ThrowIfDisposed();

            if(Process.HasExited) {
                Logger.LogWarning("既に終了したプロセス: id = {Id}, name = {ProcessName}, exit coe = {ExitCode}, exit time = {ExitTime}", Process.Id, Process.ProcessName, Process.ExitCode, Process.ExitTime);
                return;
            }

            Process.StandardInput.Write(value);
        }

        #endregion

        #region ElementBase

        protected override async Task InitializeCoreAsync(CancellationToken cancellationToken)
        {
            SettingAppStandardInputOutputSettingData setting;
            using(var context = MainDatabaseBarrier.WaitRead()) {
                var daoFactory = new AppDaoFactory(context, DatabaseStatementLoader, LoggerFactory);
                var appStandardInputOutputSettingEntityDao = daoFactory.Create<AppStandardInputOutputSettingEntityDao>();
                setting = appStandardInputOutputSettingEntityDao.SelectSettingStandardInputOutputSetting();
            }

            Font = new FontElement(setting.FontId, MainDatabaseBarrier, DatabaseStatementLoader, DatabaseCommonStatusFactory, LoggerFactory);
            await Font.InitializeAsync(cancellationToken);

            OutputForegroundColor = setting.OutputForegroundColor;
            OutputBackgroundColor = setting.OutputBackgroundColor;
            ErrorForegroundColor = setting.ErrorForegroundColor;
            ErrorBackgroundColor = setting.ErrorBackgroundColor;

            IsTopmost = setting.IsTopmost;
        }

        #endregion

        #region IViewShowStarter

        public bool CanStartShowView
        {
            get
            {
                if(ViewCreated) {
                    return false;
                }

                return IsVisible;
            }
        }

        public void StartView()
        {
            var windowItem = OrderManager.CreateStandardInputOutputWindow(this);
            windowItem.Window.Show();
            ViewCreated = true;
        }

        #endregion

        #region IViewCloseReceiver

        public bool ReceiveViewUserClosing()
        {
            if(!ProcessExited) {
                Logger.LogWarning("実行中のプロセス: id = {Id}, name = {ProcessName}", Process.Id, Process.ProcessName);
                return false;
            }

            return true;
        }

        public bool ReceiveViewClosing()
        {
            return true;
        }

        /// <inheritdoc cref="IViewCloseReceiver.ReceiveViewClosedAsync(bool, CancellationToken)"/>
        public Task ReceiveViewClosedAsync(bool isUserOperation, CancellationToken cancellationToken)
        {
            ViewCreated = false;
            return Task.CompletedTask;
        }

        #endregion

        private void Process_Exited(object? sender, EventArgs e)
        {
            ProcessExited = true;
            OutputStreamReceiver?.Dispose();
            ErrorStreamReceiver?.Dispose();
        }
    }
}
