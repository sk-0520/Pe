using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ContentTypeTextNet.Pe.Bridge.Models.Data;
using ContentTypeTextNet.Pe.Library.Common;
using ContentTypeTextNet.Pe.Library.Database;
using ContentTypeTextNet.Pe.Library.DependencyInjection;
using ContentTypeTextNet.Pe.Main.Models.Applications;
using ContentTypeTextNet.Pe.Main.Models.Applications.Configuration;
using ContentTypeTextNet.Pe.Main.Models.Applications.Database;
using ContentTypeTextNet.Pe.Main.Models.Data;
using ContentTypeTextNet.Pe.Main.Models.Database.Dao.Entity;
using ContentTypeTextNet.Pe.Main.Models.Logic;
using ContentTypeTextNet.Pe.Main.Models.Plugin;
using Microsoft.Extensions.Logging;

namespace ContentTypeTextNet.Pe.Main.Models.Manager
{
    partial class ApplicationManager
    {
        #region property

        #endregion

        #region function

        public Task CheckNewVersionsAsync(bool isDelay, CancellationToken cancellationToken)
        {
            return isDelay
                ? CheckNewVersionsCoreAsync(() => DelayCheckApplicationNewVersionAsync(cancellationToken), cancellationToken)
                : CheckNewVersionsCoreAsync(() => CheckApplicationNewVersionAsync(Models.Data.UpdateCheckKind.CheckOnly, cancellationToken), cancellationToken)
            ;
        }

        private Task CheckNewVersionsCoreAsync(Func<Task> newVersionChecker, CancellationToken cancellationToken)
        {
            var checkTask = newVersionChecker();
            checkTask.ConfigureAwait(false);
            return checkTask.ContinueWith(t => {
                if(t.IsCompletedSuccessfully) {
                    if(ApplicationUpdateInfo.NewVersionItem is null && !ExistsPluginChanges) {
                        var pluginTask = CheckPluginsNewVersionAsync(cancellationToken);
                        pluginTask.ConfigureAwait(false);
                        pluginTask.ContinueWith(t => {
                            if(t.IsCompletedSuccessfully && t.Result) {
                                ExistsPluginChanges = CheckPluginChanges();
                            }
                        });
                    }
                }
            }, cancellationToken);
        }

        /// <summary>
        /// アプリケーション新バージョン遅延チェック。
        /// </summary>
        /// <returns></returns>
        private async Task DelayCheckApplicationNewVersionAsync(CancellationToken cancellationToken)
        {
            var mainDatabaseBarrier = ApplicationDiContainer.Build<IMainDatabaseBarrier>();
            UpdateKind updateKind;
            using(var context = mainDatabaseBarrier.WaitRead()) {
                var dao = ApplicationDiContainer.Build<AppUpdateSettingEntityDao>(context, context.Implementation);
                updateKind = dao.SelectSettingUpdateSetting().UpdateKind;
            }

            if(updateKind == UpdateKind.None) {
                return;
            }

            var updateWait = ApplicationDiContainer.Build<ApplicationConfiguration>().General.UpdateWait;
            await Task.Delay(updateWait, cancellationToken).ConfigureAwait(false);
            var updateCheckKind = updateKind switch {
                UpdateKind.Notify => UpdateCheckKind.CheckOnly,
                _ => UpdateCheckKind.Update,
            };
            await CheckApplicationNewVersionAsync(updateCheckKind, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// アプリケーション新バージョンチェック。
        /// </summary>
        /// <param name="updateCheckKind"></param>
        /// <returns></returns>
        private async Task CheckApplicationNewVersionAsync(UpdateCheckKind updateCheckKind, CancellationToken cancellationToken)
        {
            if(ApplicationUpdateInfo.State == NewVersionState.None || ApplicationUpdateInfo.State == NewVersionState.Error) {
                if(ApplicationUpdateInfo.State == NewVersionState.Error) {
                    Logger.LogInformation("エラーありのため再実施");
                }
            } else {
                if(ApplicationUpdateInfo.IsReady) {
                    Logger.LogInformation("アップデート準備完了");
                } else {
                    Logger.LogInformation("アップデート排他制御中");
                }

                if(ApplicationUpdateInfo.NewVersionItem != null) {
                    await ShowNewVersionReleaseNoteAsync(ApplicationUpdateInfo.NewVersionItem, false, cancellationToken);
                } else {
                    Logger.LogInformation("アップデート情報未取得");
                }

                return;
            }

            var newVersionChecker = ApplicationDiContainer.Build<NewVersionChecker>();

            ApplicationUpdateInfo.State = NewVersionState.Checking;
            {
                var generalConfiguration = ApplicationDiContainer.Build<GeneralConfiguration>();
                var appVersion = await newVersionChecker.CheckApplicationNewVersionAsync(generalConfiguration.UpdateCheckUrlItems, cancellationToken).ConfigureAwait(false);
                if(appVersion == null) {
                    Logger.LogInformation("アップデートなし");
                    ApplicationUpdateInfo.State = NewVersionState.None;
                    return;
                }
                ApplicationUpdateInfo.NewVersionItem = appVersion;
            }

            Logger.LogInformation("アップデートあり: {Version}", ApplicationUpdateInfo.NewVersionItem.Version);

            // CheckApplicationUpdateAsync で弾いてる
            //if(BuildStatus.Version < ApplicationUpdateInfo.UpdateItem.MinimumVersion) {
            //    Logger.LogWarning("最低バージョン未満であるためバージョンアップ不可: 現在 = {0}, 要求 = {1}", BuildStatus.Version, appVersion.MinimumVersion);
            //    UpdateInfo.State = UpdateState.None;
            //    return;
            //}

            Logger.LogInformation("アップデート可能");

            var newVersionDownloader = ApplicationDiContainer.Build<NewVersionDownloader>();

            if(updateCheckKind != UpdateCheckKind.ForceUpdate) {
                try {
                    await ShowNewVersionReleaseNoteAsync(ApplicationUpdateInfo.NewVersionItem, updateCheckKind == UpdateCheckKind.CheckOnly, cancellationToken);
                } catch(Exception ex) {
                    Logger.LogError(ex, "{Message}", ex.Message);
                    ApplicationUpdateInfo.SetError(ex.Message);
                    return;
                }
            }
            if(updateCheckKind == UpdateCheckKind.CheckOnly) {
                ApplicationUpdateInfo.State = NewVersionState.None;
                return;
            }

            var environmentParameters = ApplicationDiContainer.Build<EnvironmentParameters>();
            var versionConverter = new VersionConverter();
            var downloadFileName = versionConverter.ConvertFileName(BuildStatus.Name, ApplicationUpdateInfo.NewVersionItem.Version, ApplicationUpdateInfo.NewVersionItem.Platform, ApplicationUpdateInfo.NewVersionItem.ArchiveKind);
            var downloadFilePath = Path.Combine(environmentParameters.MachineUpdateArchiveDirectory.FullName, downloadFileName);
            var downloadFile = new FileInfo(downloadFilePath);
            try {
                var skipDownload = false;
                downloadFile.Refresh();
                if(downloadFile.Exists) {
                    ApplicationUpdateInfo.State = NewVersionState.Checksumming;
                    skipDownload = await newVersionDownloader.ChecksumAsync(ApplicationUpdateInfo.NewVersionItem, downloadFile, new UserNotifyProgress(ApplicationUpdateInfo.ChecksumProgress, ApplicationUpdateInfo.CurrentLogProgress), cancellationToken);
                    if(!skipDownload) {
                        downloadFile.Delete(); // ゴミは消しとく
                    }
                }
                if(skipDownload) {
                    Logger.LogInformation("チェックサムの結果ダウンロード不要");
                    IProgress<double> progress = ApplicationUpdateInfo.DownloadProgress;
                    progress.Report(1);
                } else {
                    ApplicationUpdateInfo.State = NewVersionState.Downloading;
                    await newVersionDownloader.DownloadArchiveAsync(ApplicationUpdateInfo.NewVersionItem, downloadFile, new UserNotifyProgress(ApplicationUpdateInfo.DownloadProgress, ApplicationUpdateInfo.CurrentLogProgress), cancellationToken).ConfigureAwait(false);

                    // ここで更新しないとチェックサムでファイル無し判定を食らう
                    downloadFile.Refresh();

                    ApplicationUpdateInfo.State = NewVersionState.Checksumming;
                    var checksumOk = await newVersionDownloader.ChecksumAsync(ApplicationUpdateInfo.NewVersionItem, downloadFile, new UserNotifyProgress(ApplicationUpdateInfo.ChecksumProgress, ApplicationUpdateInfo.CurrentLogProgress), cancellationToken);
                    if(!checksumOk) {
                        Logger.LogError("チェックサム異常あり");
                        ApplicationUpdateInfo.SetError(Properties.Resources.String_Download_ChecksumError);
                        return;
                    }
                }
            } catch(Exception ex) {
                ApplicationUpdateInfo.SetError(ex.Message);
                return;
            }

            Logger.LogInformation("アップデートファイル展開");
            ApplicationUpdateInfo.State = NewVersionState.Extracting;
            try {
                //TODO: DI から取得 -> 安定稼働まではこのまま
                var directoryCleaner = new DirectoryCleaner(environmentParameters.TemporaryApplicationExtractDirectory, environmentParameters.ApplicationConfiguration.File.DirectoryRemoveWaitCount, environmentParameters.ApplicationConfiguration.File.DirectoryRemoveWaitTime, LoggerFactory);
                directoryCleaner.Clear(false);

                var archiveExtractor = ApplicationDiContainer.Build<ArchiveExtractor>();
                archiveExtractor.Extract(downloadFile, environmentParameters.TemporaryApplicationExtractDirectory, ApplicationUpdateInfo.NewVersionItem.ArchiveKind, new UserNotifyProgress(ApplicationUpdateInfo.ExtractProgress, ApplicationUpdateInfo.CurrentLogProgress));

                var scriptFactory = ApplicationDiContainer.Build<ApplicationUpdateScriptFactory>();
                var executePathParameter = scriptFactory.CreateUpdateExecutePathParameter(environmentParameters.EtcUpdateScriptFile, environmentParameters.TemporaryDirectory, environmentParameters.TemporaryApplicationExtractDirectory, environmentParameters.RootDirectory);
                ApplicationUpdateInfo.Path = executePathParameter;
                ApplicationUpdateInfo.State = NewVersionState.Ready;

                // アップデートアーカイブのローテート
                var fileRotator = new FileRotator();
                fileRotator.ExecuteExtensions(
                    environmentParameters.MachineUpdateArchiveDirectory,
                    ["zip", "7z"],
                    environmentParameters.ApplicationConfiguration.Backup.ArchiveCount,
                    ex => {
                        Logger.LogWarning(ex, "{Message}", ex.Message);
                        return true;
                    }
                );

                // リリースノート再表示
                await ShowNewVersionReleaseNoteAsync(ApplicationUpdateInfo.NewVersionItem, false, cancellationToken);

            } catch(Exception ex) {
                Logger.LogError(ex, "{Message}", ex.Message);
                ApplicationUpdateInfo.SetError(ex.Message);
            }
        }

        private PluginInstaller CreatePluginInstaller(EnvironmentParameters environmentParameters)
        {
            var pluginInstaller = new PluginInstaller(
                ApplicationDiContainer.Build<PluginContainer>(),
                ApplicationDiContainer.Build<PluginConstructorContext>(),
                Logging.PauseReceiveLog,
                environmentParameters,
                ApplicationDiContainer.Build<IDatabaseStatementLoader>(),
                DatabaseCommonStatusFactory,
                ApplicationDiContainer.Build<TimeProvider>(),
                ApplicationDiContainer.Build<LoggerFactory>()
            );

            return pluginInstaller;
        }

        private async Task<bool> CheckPluginNewVersionAsync(PluginId pluginId, Version pluginVersion, CancellationToken cancellationToken)
        {
            var apiConfiguration = ApplicationDiContainer.Build<ApiConfiguration>();
            var environmentParameters = ApplicationDiContainer.Build<EnvironmentParameters>();
            var newVersionChecker = ApplicationDiContainer.Build<NewVersionChecker>();
            var mainDatabaseBarrier = ApplicationDiContainer.Get<IMainDatabaseBarrier>();
            var temporaryDatabaseBarrier = ApplicationDiContainer.Build<ITemporaryDatabaseBarrier>();
            var statementLoader = ApplicationDiContainer.Build<IDatabaseStatementLoader>();

            // 新バージョンチェック
            IReadOnlyList<string> urls;
            using(var context = mainDatabaseBarrier.WaitRead()) {
                var daoFactory = new AppDaoFactory(context, statementLoader, LoggerFactory);
                var pluginVersionChecksEntityDao = daoFactory.Create<PluginVersionChecksEntityDao>();
                urls = pluginVersionChecksEntityDao.SelectPluginVersionCheckUrls(pluginId).ToArray();
            }

            var newVersionItem = await newVersionChecker.CheckPluginNewVersionAsync(apiConfiguration.ServerPluginInformation, pluginId, pluginVersion, urls, cancellationToken);
            if(newVersionItem is null) {
                return false;
            }

            // 最新バージョンアーカイブ取得
            var newVersionDownloader = ApplicationDiContainer.Build<NewVersionDownloader>();
            var notifyProgress = ApplicationDiContainer.Build<NullNotifyProgress>();
            var versionConverter = ApplicationDiContainer.Build<VersionConverter>();

            var pluginDownloadDirectoryPath = Path.Join(environmentParameters.MachineUpdatePluginDirectory.FullName, PluginUtility.ConvertDirectoryName(pluginId));
            var pluginDownloadFileName = PathUtility.AddExtension(versionConverter.ToFileString(newVersionItem.Version), newVersionChecker.GetExtension(newVersionItem));
            var pluginArchivePath = Path.Join(pluginDownloadDirectoryPath, pluginDownloadFileName);
            var pluginArchiveFile = new FileInfo(pluginArchivePath);
            pluginArchiveFile.Refresh();
            var skipDownload = false;
            if(pluginArchiveFile.Exists) {
                skipDownload = await newVersionDownloader.ChecksumAsync(newVersionItem, pluginArchiveFile, notifyProgress, cancellationToken);
                if(skipDownload) {
                    Logger.LogInformation("[{PluginId}] 既存ファイルのチェックサムは正常", pluginId);
                } else {
                    pluginArchiveFile.Delete();
                }
            }
            if(!skipDownload) {
                IOUtility.MakeFileParentDirectory(pluginArchiveFile);
                await newVersionDownloader.DownloadArchiveAsync(newVersionItem, pluginArchiveFile, notifyProgress, cancellationToken);

                // ここで更新しないとチェックサムでファイル無し判定を食らう(知らんけど CheckApplicationNewVersionAsync でそう言ってる)
                pluginArchiveFile.Refresh();

                var checksumOk = await newVersionDownloader.ChecksumAsync(newVersionItem, pluginArchiveFile, notifyProgress, cancellationToken);
                if(!checksumOk) {
                    Logger.LogError("[{PluginId}] チェックサム異常あり", pluginId);
                    return false;
                }
            }

            // ファイル展開
            IReadOnlyList<PluginInstallData> installItems;
            using(var context = temporaryDatabaseBarrier.WaitRead()) {
                var installPluginsEntityDao = ApplicationDiContainer.Build<InstallPluginsEntityDao>(context, context.Implementation);
                installItems = installPluginsEntityDao.SelectInstallPlugins().ToArray();
            }

            var pluginInstaller = CreatePluginInstaller(environmentParameters);
            var pluginInstallData = await pluginInstaller.InstallPluginArchiveAsync(pluginArchiveFile, newVersionItem.ArchiveKind, false, installItems, PluginInstallAssemblyMode.Process, ApplicationDiContainer.Build<ITemporaryDatabaseBarrier>());

            Logger.LogInformation("{PluginInstallData}", pluginInstallData);

            return true;
        }

        private async Task<bool> CheckPluginsNewVersionAsync(CancellationToken cancellationToken)
        {
            var mainDatabaseBarrier = ApplicationDiContainer.Get<IMainDatabaseBarrier>();
            PluginLastUsedData[] lastUsedPlugins;
            using(var context = mainDatabaseBarrier.WaitRead()) {
                var pluginsEntityDao = ApplicationDiContainer.Build<PluginsEntityDao>(context, context.Implementation);
                lastUsedPlugins = pluginsEntityDao.SelectAllLastUsedPlugins().ToArray();
            }
            var newVersionPlugins = new Dictionary<PluginId, bool>(lastUsedPlugins.Length);
            foreach(var lastUsePlugin in lastUsedPlugins) {
                try {
                    var newVersion = await CheckPluginNewVersionAsync(lastUsePlugin.PluginId, lastUsePlugin.Version, cancellationToken);
                    newVersionPlugins[lastUsePlugin.PluginId] = newVersion;
                } catch(Exception ex) {
                    Logger.LogError(ex, "[{PluginId}] {Message}", lastUsePlugin.PluginId, ex.Message);
                    newVersionPlugins[lastUsePlugin.PluginId] = false;
                }
            }
            foreach(var pair in newVersionPlugins) {
                Logger.LogInformation("{Key}: {Value}", pair.Key, pair.Value);
            }

            return newVersionPlugins.Any(i => i.Value);
        }

        #endregion
    }
}
