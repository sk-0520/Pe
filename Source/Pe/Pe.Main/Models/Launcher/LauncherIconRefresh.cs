using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using ContentTypeTextNet.Pe.Bridge.Models;
using ContentTypeTextNet.Pe.Bridge.Models.Data;
using ContentTypeTextNet.Pe.Library.Database;
using ContentTypeTextNet.Pe.Main.Models.Applications;
using ContentTypeTextNet.Pe.Main.Models.Applications.Database;
using ContentTypeTextNet.Pe.Main.Models.Data;
using ContentTypeTextNet.Pe.Main.Models.Database;
using ContentTypeTextNet.Pe.Main.Models.Database.Dao.Entity;
using ContentTypeTextNet.Pe.Main.Models.Logic;
using ContentTypeTextNet.Pe.Main.Models.Manager;
using ContentTypeTextNet.Pe.Main.Models.Platform;
using Microsoft.Extensions.Logging;

namespace ContentTypeTextNet.Pe.Main.Models.Launcher
{
    internal sealed class LauncherIconRefreshLoader: LauncherIconLoader
    {
        public LauncherIconRefreshLoader(LauncherItemId launcherItemId, IMainDatabaseBarrier mainDatabaseBarrier, ILargeDatabaseBarrier largeDatabaseBarrier, IDatabaseStatementLoader databaseStatementLoader, EnvironmentPathExecuteFileCache environmentPathExecuteFileCache, IDatabaseCommonStatusFactory databaseCommonStatusFactory, TimeProvider timeProvider, ILoggerFactory loggerFactory)
            : base(launcherItemId, mainDatabaseBarrier, largeDatabaseBarrier, databaseStatementLoader, null, environmentPathExecuteFileCache, databaseCommonStatusFactory, timeProvider, loggerFactory)
        { }

        #region property

        #endregion

        #region function

        [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1849:非同期メソッドの場合に非同期メソッドを呼び出す", Justification = "async しない前提の実装")]
        public Task LoadAndSaveAsync(IconScale iconScale, CancellationToken cancellationToken)
        {
            // アイコンパス取得
            var launcherIconData = GetIconData();

            // アイコン取得
            Logger.LogDebug("ランチャーアイテムのアイコン取得開始: {IconScale}, [{Path}], [{Icon}], {LauncherItemId}", iconScale, launcherIconData.Path, launcherIconData.Icon, LauncherItemId);

            GetImageAsync(launcherIconData, iconScale, true, cancellationToken).ContinueWith(t => {
                try {
                    if(t.IsCompletedSuccessfully) {
                        var image = t.Result;
                        if(image != null) {
                            // 内部でシャットダウン
                            Logger.LogDebug("ランチャーアイテムのアイコン更新開始: {IconScale}, {LauncherItemId}", iconScale, LauncherItemId);
                            return SaveImageAsync(image, iconScale);
                        } else {
                            Logger.LogDebug("ランチャーアイテムのアイコン更新失敗: {IconScale}, {LauncherItemId}", iconScale, LauncherItemId);
                        }
                    } else {
                        Logger.LogDebug("ランチャーアイテムのアイコン取得停止: {IconScale}, {LauncherItemId}", iconScale, LauncherItemId);
                    }
                    return Task.CompletedTask;
                } finally {
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            });

            return Task.CompletedTask;
        }

        #endregion
    }


    public class LauncherIconRefresher: ICronExecutor
    {
        public LauncherIconRefresher(TimeSpan refreshTime, IMainDatabaseBarrier mainDatabaseBarrier, ILargeDatabaseBarrier largeDatabaseBarrier, IDatabaseStatementLoader databaseStatementLoader, IOrderManager orderManager, INotifyManager notifyManager, EnvironmentPathExecuteFileCache environmentPathExecuteFileCache, IDatabaseCommonStatusFactory databaseCommonStatusFactory, TimeProvider timeProvider, ILoggerFactory loggerFactory)
        {
            LoggerFactory = loggerFactory;
            Logger = LoggerFactory.CreateLogger(GetType());
            RefreshTime = refreshTime;
            MainDatabaseBarrier = mainDatabaseBarrier;
            LargeDatabaseBarrier = largeDatabaseBarrier;
            DatabaseStatementLoader = databaseStatementLoader;
            OrderManager = orderManager;
            NotifyManager = notifyManager;
            EnvironmentPathExecuteFileCache = environmentPathExecuteFileCache;
            DatabaseCommonStatusFactory = databaseCommonStatusFactory;
            TimeProvider = timeProvider;
        }

        #region property

        /// <inheritdoc cref="ILoggerFactory"/>
        private ILoggerFactory LoggerFactory { get; }
        /// <inheritdoc cref="ILogger"/>
        private ILogger Logger { get; }

        private TimeSpan RefreshTime { get; }
        private EnvironmentPathExecuteFileCache EnvironmentPathExecuteFileCache { get; }
        private IDatabaseCommonStatusFactory DatabaseCommonStatusFactory { get; }
        private TimeProvider TimeProvider { get; }

        private IMainDatabaseBarrier MainDatabaseBarrier { get; }
        private ILargeDatabaseBarrier LargeDatabaseBarrier { get; }
        private IDatabaseStatementLoader DatabaseStatementLoader { get; }

        private IOrderManager OrderManager { get; }
        private INotifyManager NotifyManager { get; }

        #endregion

        #region function

        private bool IsNeedUpdate(LauncherIconStatus launcherIconStatus, [DateTimeKind(DateTimeKind.Utc)] DateTime dateTime)
        {
            return true;// RefreshTime < (dateTime - launcherIconStatus.LastUpdatedTimestamp);
        }

        private IReadOnlyList<LauncherIconStatus> GetUpdateTarget(LauncherItemId launcherItemIs)
        {
            using var context = LargeDatabaseBarrier.WaitRead();
            var daoFactory = new AppDaoFactory(context, DatabaseStatementLoader, LoggerFactory);
            var launcherItemIconsEntityDao = daoFactory.Create<LauncherItemIconsEntityDao>();
            var status = launcherItemIconsEntityDao.SelectLauncherItemIconAllStatus(launcherItemIs)
                .Where(i => IsNeedUpdate(i, TimeProvider.GetUtcNow().UtcDateTime))
                .ToArray()
            ;
            return status;
        }

        private Task UpdateTargetAsync(LauncherItemId launcherItemId, LauncherIconStatus target, CancellationToken cancellationToken)
        {
            using(var context = LargeDatabaseBarrier.WaitRead()) {
                var daoFactory = new AppDaoFactory(context, DatabaseStatementLoader, LoggerFactory);
                var launcherItemIconsEntityDao = daoFactory.Create<LauncherItemIconsEntityDao>();
                var nowStatus = launcherItemIconsEntityDao.SelectLauncherItemIconKeyStatus(launcherItemId, target.IconScale);
                if(nowStatus == null) {
                    // 対象アイテムは破棄された
                    return Task.CompletedTask;
                }
                if(!IsNeedUpdate(nowStatus, TimeProvider.GetUtcNow().UtcDateTime)) {
                    // 対象アイテムはすでに更新された(待っている間にユーザー操作で変更された)
                    return Task.CompletedTask;
                }
            }

            var loader = new LauncherIconRefreshLoader(launcherItemId, MainDatabaseBarrier, LargeDatabaseBarrier, DatabaseStatementLoader, EnvironmentPathExecuteFileCache, DatabaseCommonStatusFactory, TimeProvider, LoggerFactory);
            return loader.LoadAndSaveAsync(target.IconScale, cancellationToken);
        }

        #endregion

        #region ICronExecutor

        /// <inheritdoc cref="ICronExecutor.ExecuteAsync(CancellationToken)"/>
        public Task ExecuteAsync(CancellationToken cancellationToken)
        {
            var allLauncherItemIds = MainDatabaseBarrier.ReadData(c => {
                var daoFactory = new AppDaoFactory(c, DatabaseStatementLoader, LoggerFactory);
                var dao = daoFactory.Create<LauncherItemsEntityDao>();
                return dao.SelectAllLauncherItemIds().ToArray();
            });

            return Task.Run(async () => {
                Logger.LogInformation("ランチャーアイテムのアイコンを更新開始");

                var refreshedLauncherItemsIds = new List<LauncherItemId>(allLauncherItemIds.Length);

                foreach(var launcherItemId in allLauncherItemIds) {
                    cancellationToken.ThrowIfCancellationRequested();

                    var targets = GetUpdateTarget(launcherItemId);

                    if(targets.Count != 0) {
                        foreach(var target in targets) {
                            cancellationToken.ThrowIfCancellationRequested();
                            await UpdateTargetAsync(launcherItemId, target, cancellationToken);
                        }
                        refreshedLauncherItemsIds.Add(launcherItemId);
                    }
                }

                // 結構ちらつくし次回表示の際まで待機する方針のため更新通知は行わない
                /*
                foreach(var launcherItemId in refreshedLauncherItemsIds) {
                    OrderManager.RefreshLauncherItemElement(launcherItemId);
                }
                foreach(var launcherItemId in refreshedLauncherItemsIds) {
                    NotifyManager.SendLauncherItemChanged(launcherItemId);
                }
                */


                Logger.LogInformation("ランチャーアイテムのアイコンを更新終了");
            }, cancellationToken);
        }

        #endregion
    }
}
