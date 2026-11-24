using System;
using System.Threading;
using System.Threading.Tasks;
using ContentTypeTextNet.Pe.Bridge.Models;
using ContentTypeTextNet.Pe.Bridge.Models.Data;
using ContentTypeTextNet.Pe.Library.Database;
using ContentTypeTextNet.Pe.Main.Models.Applications;
using ContentTypeTextNet.Pe.Main.Models.Applications.Database;
using ContentTypeTextNet.Pe.Main.Models.Logic;
using ContentTypeTextNet.Pe.Main.Models.Manager;
using ContentTypeTextNet.Pe.Main.Models.Manager.Setting;
using Microsoft.Extensions.Logging;

namespace ContentTypeTextNet.Pe.Main.Models.Element.Setting
{
    /// <summary>
    /// 各設定項目の親。
    /// </summary>
    public abstract class SettingEditorElementBase: ElementBase
    {
        protected SettingEditorElementBase(ISettingNotifyManager settingNotifyManager, IClipboardManager clipboardManager, IMainDatabaseBarrier mainDatabaseBarrier, ILargeDatabaseBarrier largeDatabaseBarrier, ITemporaryDatabaseBarrier temporaryDatabaseBarrier, IDatabaseStatementLoader databaseStatementLoader, IIdFactory idFactory, IImageLoader imageLoader, IMediaConverter mediaConverter, IPolicy policy, IContextDispatcher contextDispatcher, TimeProvider timeProvider, ILoggerFactory loggerFactory)
            : base(loggerFactory)
        {
            SettingNotifyManager = settingNotifyManager;
            ClipboardManager = clipboardManager;

            MainDatabaseBarrier = mainDatabaseBarrier;
            LargeDatabaseBarrier = largeDatabaseBarrier;
            TemporaryDatabaseBarrier = temporaryDatabaseBarrier;
            DatabaseStatementLoader = databaseStatementLoader;

            TimeProvider = timeProvider;
            IdFactory = idFactory;
            ImageLoader = imageLoader;
            MediaConverter = mediaConverter;
            Policy = policy;
            ContextDispatcher = contextDispatcher;

            SettingNotifyManager.LauncherItemRemoved += SettingNotifyManager_LauncherItemRemoved;
        }

        #region property

        protected TimeProvider TimeProvider { get; }

        protected ISettingNotifyManager SettingNotifyManager { get; }
        protected IClipboardManager ClipboardManager { get; }

        protected IMainDatabaseBarrier MainDatabaseBarrier { get; }
        protected ILargeDatabaseBarrier LargeDatabaseBarrier { get; }
        protected ITemporaryDatabaseBarrier TemporaryDatabaseBarrier { get; }
        protected IDatabaseStatementLoader DatabaseStatementLoader { get; }
        protected IIdFactory IdFactory { get; }
        protected IImageLoader ImageLoader { get; }
        protected IMediaConverter MediaConverter { get; }
        protected IPolicy Policy { get; }
        protected IContextDispatcher ContextDispatcher { get; }

        public bool IsLoaded { get; private set; }

        #endregion

        #region function

        protected abstract Task LoadCoreAsync(CancellationToken cancellationToken);

        public async Task LoadAsync(CancellationToken cancellationToken)
        {
            if(IsLoaded) {
                throw new InvalidOperationException(nameof(IsLoaded));
            }

            await LoadCoreAsync(cancellationToken);

            IsLoaded = true;
        }

        protected abstract void SaveCore(IDatabaseContextPack contextPack);

        public void Save(IDatabaseContextPack contextPack)
        {
            if(!IsLoaded) {
                throw new InvalidOperationException(nameof(IsLoaded));
            }

            SaveCore(contextPack);
        }

        protected virtual void ReceiveLauncherItemRemoved(LauncherItemId launcherItemId)
        { }

        #endregion

        #region ElementBase

        protected override Task InitializeCoreAsync(CancellationToken cancellationToken)
        {
            //NOTE: 設定処理では初期かではなくページ切り替え処理であれこれ頑張る
            return Task.CompletedTask;
        }

        protected override void Dispose(bool disposing)
        {
            if(!IsDisposed) {
                SettingNotifyManager.LauncherItemRemoved -= SettingNotifyManager_LauncherItemRemoved;
            }

            base.Dispose(disposing);
        }


        #endregion

        private void SettingNotifyManager_LauncherItemRemoved(object? sender, LauncherItemRemovedEventArgs e)
        {
            ReceiveLauncherItemRemoved(e.LauncherItemId);
        }
    }
}
