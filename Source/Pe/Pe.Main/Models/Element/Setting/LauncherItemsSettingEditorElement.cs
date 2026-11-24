using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ContentTypeTextNet.Pe.Bridge.Models;
using ContentTypeTextNet.Pe.Bridge.Models.Data;
using ContentTypeTextNet.Pe.Bridge.Plugin.Addon;
using ContentTypeTextNet.Pe.Library.Database;
using ContentTypeTextNet.Pe.Main.Models.Applications;
using ContentTypeTextNet.Pe.Main.Models.Applications.Database;
using ContentTypeTextNet.Pe.Main.Models.Data;
using ContentTypeTextNet.Pe.Main.Models.Database;
using ContentTypeTextNet.Pe.Main.Models.Database.Dao.Entity;
using ContentTypeTextNet.Pe.Main.Models.Launcher;
using ContentTypeTextNet.Pe.Main.Models.Logic;
using ContentTypeTextNet.Pe.Main.Models.Manager;
using ContentTypeTextNet.Pe.Main.Models.Manager.Setting;
using ContentTypeTextNet.Pe.Main.Models.Platform;
using ContentTypeTextNet.Pe.Main.Models.Plugin;
using ContentTypeTextNet.Pe.Main.Models.Plugin.Addon;
using Microsoft.Extensions.Logging;

namespace ContentTypeTextNet.Pe.Main.Models.Element.Setting
{
    public class LauncherItemsSettingEditorElement: SettingEditorElementBase
    {
        public LauncherItemsSettingEditorElement(ObservableCollection<LauncherItemSettingEditorElement> allLauncherItems, PluginContainer pluginContainer, LauncherItemAddonContextFactory launcherItemAddonContextFactory, ISettingNotifyManager settingNotifyManager, IClipboardManager clipboardManager, IMainDatabaseBarrier mainDatabaseBarrier, ILargeDatabaseBarrier largeDatabaseBarrier, ITemporaryDatabaseBarrier temporaryDatabaseBarrier, IDatabaseStatementLoader databaseStatementLoader, IIdFactory idFactory, IImageLoader imageLoader, IMediaConverter mediaConverter, IPolicy policy, IContextDispatcher contextDispatcher, EnvironmentPathExecuteFileCache environmentPathExecuteFileCache, IDatabaseCommonStatusFactory databaseCommonStatusFactory, TimeProvider timeProvider, ILoggerFactory loggerFactory)
            : base(settingNotifyManager, clipboardManager, mainDatabaseBarrier, largeDatabaseBarrier, temporaryDatabaseBarrier, databaseStatementLoader, idFactory, imageLoader, mediaConverter, policy, contextDispatcher, timeProvider, loggerFactory)
        {
            AllLauncherItems = allLauncherItems;
            PluginContainer = pluginContainer;
            EnvironmentPathExecuteFileCache = environmentPathExecuteFileCache;
            DatabaseCommonStatusFactory = databaseCommonStatusFactory;

            LauncherItemAddonContextFactory = launcherItemAddonContextFactory;

            var addons = new List<IAddon>();
            var addonIds = pluginContainer.Addon.GetLauncherItemAddonIds();
            var addonPlugins = pluginContainer.Plugins.OfType<IAddon>().ToArray();
            foreach(var addonId in addonIds) {
                var addon = addonPlugins.FirstOrDefault(i => i.PluginInformation.PluginIdentifiers.PluginId == addonId);
                if(addon != null) {
                    addons.Add(addon);
                } else {
                    Logger.LogWarning("アドオンプラグインが存在しない: {PluginId}", addonId);
                }
            }
            Addons = addons;
        }

        #region property

        private EnvironmentPathExecuteFileCache EnvironmentPathExecuteFileCache { get; }
        private IDatabaseCommonStatusFactory DatabaseCommonStatusFactory { get; }
        public ObservableCollection<LauncherItemSettingEditorElement> AllLauncherItems { get; }
        PluginContainer PluginContainer { get; }

        public IReadOnlyList<IAddon> Addons { get; }
        LauncherItemAddonContextFactory LauncherItemAddonContextFactory { get; }
        #endregion

        #region function

        public void RemoveItem(LauncherItemId launcherItemId)
        {
            ThrowIfDisposed();

            var item = AllLauncherItems.First(i => i.LauncherItemId == launcherItemId);
            var launcherItemKind = item.Kind;
            AllLauncherItems.Remove(item);
            item.Dispose();

            // DBから物理削除
            using(var mainDatabaseContext = MainDatabaseBarrier.WaitWrite())
            using(var largeDatabaseContext = LargeDatabaseBarrier.WaitWrite())
            using(var temporaryDatabaseContext = TemporaryDatabaseBarrier.WaitWrite()) {
                var launcherEntityEraser = new LauncherEntityEraser(launcherItemId, launcherItemKind, mainDatabaseContext, largeDatabaseContext, temporaryDatabaseContext, DatabaseStatementLoader, LoggerFactory);
                launcherEntityEraser.Execute();

                temporaryDatabaseContext.Commit();
                largeDatabaseContext.Commit();
                mainDatabaseContext.Commit();
            }

            SettingNotifyManager.SendLauncherItemRemove(launcherItemId);
        }

        public async Task<LauncherItemId> AddNewItemAsync(LauncherItemKind kind, LauncherSeparatorKind launcherSeparatorKind, PluginId pluginId, CancellationToken cancellationToken)
        {
            ThrowIfDisposed();

            var newLauncherItemId = IdFactory.CreateLauncherItemId();
            var launcherFactory = new LauncherFactory(IdFactory, LoggerFactory);
            var launcherItemManager = new LauncherItemManager();

            using(var context = MainDatabaseBarrier.WaitWrite()) {
                var daoFactory = new AppDaoFactory(context, DatabaseStatementLoader, LoggerFactory);
                var launcherItemsDao = daoFactory.Create<LauncherItemsEntityDao>();

                var item = new LauncherItemData() {
                    LauncherItemId = newLauncherItemId,
                    Kind = kind,
                    Name = launcherItemManager.CreateNewName(kind, AllLauncherItems.Select(i => i.Name).ToArray()),
                };

                item.IsEnabledCommandLauncher = true;
                switch(kind) {
                    case LauncherItemKind.File:
                    case LauncherItemKind.Addon:
                        break;

                    case LauncherItemKind.Separator:
                        item.IsEnabledCommandLauncher = false;
                        break;

                    default:
                        throw new NotImplementedException();
                }
                launcherItemsDao.InsertLauncherItem(item, DatabaseCommonStatusFactory.CreateCurrentAccount());

                switch(kind) {
                    case LauncherItemKind.File: {
                            Debug.Assert(pluginId == PluginId.Empty);
                            Debug.Assert(launcherSeparatorKind == LauncherSeparatorKind.None);

                            var launcherFilesDao = daoFactory.Create<LauncherFilesEntityDao>();
                            var launcherRedoItemsEntityDao = daoFactory.Create<LauncherRedoItemsEntityDao>();

                            var file = new LauncherFileData();
                            launcherFilesDao.InsertFile(item.LauncherItemId, file, DatabaseCommonStatusFactory.CreateCurrentAccount());
                            launcherRedoItemsEntityDao.InsertRedoItem(item.LauncherItemId, LauncherRedoData.GetDisable(), DatabaseCommonStatusFactory.CreateCurrentAccount());
                        }
                        break;

                    case LauncherItemKind.StoreApp: {
                            Debug.Assert(pluginId == PluginId.Empty);
                            Debug.Assert(launcherSeparatorKind == LauncherSeparatorKind.None);

                            var launcherStoreAppsEntityDao = daoFactory.Create<LauncherStoreAppsEntityDao>();

                            var store = new LauncherStoreAppData();
                            launcherStoreAppsEntityDao.InsertStoreApp(item.LauncherItemId, store, DatabaseCommonStatusFactory.CreateCurrentAccount());
                        }
                        break;

                    case LauncherItemKind.Addon: {
                            Debug.Assert(pluginId != PluginId.Empty);
                            Debug.Assert(launcherSeparatorKind == LauncherSeparatorKind.None);

                            var launcherAddonsEntityDao = daoFactory.Create<LauncherAddonsEntityDao>();

                            launcherAddonsEntityDao.InsertAddonPluginId(item.LauncherItemId, pluginId, DatabaseCommonStatusFactory.CreateCurrentAccount());
                        }
                        break;

                    case LauncherItemKind.Separator: {
                            Debug.Assert(pluginId == PluginId.Empty);

                            var launcherSeparatorsEntityDao = daoFactory.Create<LauncherSeparatorsEntityDao>();

                            var data = new LauncherSeparatorData() {
                                Kind = launcherSeparatorKind,
                                Width = 1,
                            };
                            launcherSeparatorsEntityDao.InsertSeparator(item.LauncherItemId, data, DatabaseCommonStatusFactory.CreateCurrentAccount());
                        }
                        break;

                    default:
                        throw new NotImplementedException();
                }

                context.Commit();
            }

            var customizeEditor = new LauncherItemSettingEditorElement(newLauncherItemId, new LauncherItemAddonFinder(PluginContainer.Addon, LoggerFactory), LauncherItemAddonContextFactory, ClipboardManager, MainDatabaseBarrier, LargeDatabaseBarrier, TemporaryDatabaseBarrier, DatabaseStatementLoader, EnvironmentPathExecuteFileCache, DatabaseCommonStatusFactory, TimeProvider, LoggerFactory);
            await customizeEditor.InitializeAsync(cancellationToken);

            AllLauncherItems.Add(customizeEditor);

            return newLauncherItemId;
        }

        /// <summary>
        /// ファイルを登録する。
        /// </summary>
        /// <remarks>
        /// <para>TODO: <see cref="LauncherToolbar.LauncherToolbarElement.RegisterFile"/>と重複</para>
        /// </remarks>
        /// <param name="filePath">対象ファイルパス。</param>
        /// <param name="expandShortcut"><paramref name="filePath"/>がショートカットの場合にショートカットの内容を登録するか</param>
        public async Task<LauncherItemId> RegisterFileAsync(string filePath, bool expandShortcut, CancellationToken cancellationToken)
        {
            ThrowIfDisposed();

            var file = new FileInfo(filePath);
            var launcherFactory = new LauncherFactory(IdFactory, LoggerFactory);
            var data = launcherFactory.FromFile(file, expandShortcut);
            var tags = launcherFactory.GetTags(file).ToArray();

            using(var context = MainDatabaseBarrier.WaitWrite()) {
                var daoFactory = new AppDaoFactory(context, DatabaseStatementLoader, LoggerFactory);
                var launcherItemsDao = daoFactory.Create<LauncherItemsEntityDao>();
                var launcherTagsDao = daoFactory.Create<LauncherTagsEntityDao>();
                var launcherFilesDao = daoFactory.Create<LauncherFilesEntityDao>();
                var launcherGroupItemsDao = daoFactory.Create<LauncherGroupItemsEntityDao>();
                var launcherRedoItemsEntityDao = daoFactory.Create<LauncherRedoItemsEntityDao>();

                launcherItemsDao.InsertLauncherItem(data.Item, DatabaseCommonStatusFactory.CreateCurrentAccount());
                launcherFilesDao.InsertFile(data.Item.LauncherItemId, data.File, DatabaseCommonStatusFactory.CreateCurrentAccount());
                launcherTagsDao.InsertTags(data.Item.LauncherItemId, tags, DatabaseCommonStatusFactory.CreateCurrentAccount());
                launcherRedoItemsEntityDao.InsertRedoItem(data.Item.LauncherItemId, LauncherRedoData.GetDisable(), DatabaseCommonStatusFactory.CreateCurrentAccount());

                context.Commit();
            }

            var customizeEditor = new LauncherItemSettingEditorElement(data.Item.LauncherItemId, new LauncherItemAddonFinder(PluginContainer.Addon, LoggerFactory), LauncherItemAddonContextFactory, ClipboardManager, MainDatabaseBarrier, LargeDatabaseBarrier, TemporaryDatabaseBarrier, DatabaseStatementLoader, EnvironmentPathExecuteFileCache, DatabaseCommonStatusFactory, TimeProvider, LoggerFactory);
            await customizeEditor.InitializeAsync(cancellationToken);

            AllLauncherItems.Add(customizeEditor);

            return data.Item.LauncherItemId;
        }

        #endregion

        #region SettingEditorElementBase

        protected override Task LoadCoreAsync(CancellationToken cancellationToken)
        {
            ThrowIfDisposed();

            /* なにしたかったんだこれ
            IReadOnlyList<Guid> launcherItemIds;
            using(var commander = MainDatabaseBarrier.WaitRead()) {
                var launcherItemsEntityDao = new LauncherItemsEntityDao(commander, StatementLoader, commander.Implementation, LoggerFactory);
                launcherItemIds = launcherItemsEntityDao.SelectAllLauncherItemIds().ToList();
            }
            */

            //Items.Clear();
            //foreach(var launcherItemId in launcherItemIds) {
            //    var customizeEditor = new LauncherItemCustomizeEditorElement(launcherItemId, ClipboardManager, MainDatabaseBarrier, FileDatabaseBarrier, StatementLoader, LoggerFactory);
            //    customizeEditor.Initialize();

            //    var iconPack = LauncherIconLoaderPackFactory.CreatePack(launcherItemId, MainDatabaseBarrier, FileDatabaseBarrier, StatementLoader, ContextDispatcher, LoggerFactory);
            //    var launcherIconElement = new LauncherIconElement(launcherItemId, iconPack, LoggerFactory);
            //    launcherIconElement.Initialize();

            //    var item = LauncherItemWithIconElement.Create(customizeEditor, launcherIconElement, LoggerFactory);
            //    Items.Add(item);
            //}

            return Task.CompletedTask;
        }

        protected override void SaveCore(IDatabaseContextPack contextPack)
        {
            foreach(var item in AllLauncherItems.Where(i => !i.IsLazyLoad)) {
                var needIconClear = item.SaveItem(contextPack);
                if(needIconClear) {
                    item.ClearIcon(contextPack.Large);
                }
            }
        }

        #endregion
    }
}
