using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;
using ContentTypeTextNet.Pe.Bridge.Models.Data;
using ContentTypeTextNet.Pe.Bridge.Plugin;
using ContentTypeTextNet.Pe.Bridge.Plugin.Addon;
using ContentTypeTextNet.Pe.Bridge.Plugin.Preferences;
using ContentTypeTextNet.Pe.Library.Common;
using ContentTypeTextNet.Pe.Library.Common.Linq;
using ContentTypeTextNet.Pe.Library.Database;
using ContentTypeTextNet.Pe.Main.Models.Applications;
using ContentTypeTextNet.Pe.Main.Models.Applications.Database;
using ContentTypeTextNet.Pe.Main.Models.Data;
using ContentTypeTextNet.Pe.Main.Models.Database;
using ContentTypeTextNet.Pe.Main.Models.Database.Dao.Domain;
using ContentTypeTextNet.Pe.Main.Models.Database.Dao.Entity;
using ContentTypeTextNet.Pe.Main.Models.Launcher;
using ContentTypeTextNet.Pe.Main.Models.Manager;
using ContentTypeTextNet.Pe.Main.Models.Platform;
using ContentTypeTextNet.Pe.Main.Models.Plugin.Addon;
using Microsoft.Extensions.Logging;

namespace ContentTypeTextNet.Pe.Main.Models.Element.LauncherItemCustomize
{
    /// <summary>
    /// ランチャーアイテム編集処理。
    /// </summary>
    public class LauncherItemCustomizeEditorElement: ElementBase, ILauncherItemId
    {
        #region variable

        private bool _isLazyLoad;

        #endregion

        public LauncherItemCustomizeEditorElement(LauncherItemId launcherItemId, ILauncherItemAddonFinder launcherItemAddonFinder, LauncherItemAddonContextFactory launcherItemAddonContextFactory, IClipboardManager clipboardManager, IMainDatabaseBarrier mainDatabaseBarrier, ILargeDatabaseBarrier largeDatabaseBarrier, ITemporaryDatabaseBarrier temporaryDatabaseBarrier, IDatabaseStatementLoader databaseStatementLoader, EnvironmentPathExecuteFileCache environmentPathExecuteFileCache, IDatabaseCommonStatusFactory databaseCommonStatusFactory, TimeProvider timeProvider, ILoggerFactory loggerFactory)
            : base(loggerFactory)
        {
            LauncherItemId = launcherItemId;
            LauncherItemAddonFinder = launcherItemAddonFinder;
            LauncherItemAddonContextFactory = launcherItemAddonContextFactory;
            EnvironmentPathExecuteFileCache = environmentPathExecuteFileCache;
            DatabaseCommonStatusFactory = databaseCommonStatusFactory;
            TimeProvider = timeProvider;
            ClipboardManager = clipboardManager;
            MainDatabaseBarrier = mainDatabaseBarrier;
            LargeDatabaseBarrier = largeDatabaseBarrier;
            TemporaryDatabaseBarrier = temporaryDatabaseBarrier;
            DatabaseStatementLoader = databaseStatementLoader;
        }

        #region property

        private ILauncherItemAddonFinder LauncherItemAddonFinder { get; }
        private IMainDatabaseBarrier MainDatabaseBarrier { get; }
        private ILargeDatabaseBarrier LargeDatabaseBarrier { get; }
        private ITemporaryDatabaseBarrier TemporaryDatabaseBarrier { get; }
        private IDatabaseStatementLoader DatabaseStatementLoader { get; }
        private LauncherItemAddonContextFactory LauncherItemAddonContextFactory { get; }
        private IClipboardManager ClipboardManager { get; }
        private EnvironmentPathExecuteFileCache EnvironmentPathExecuteFileCache { get; }
        private IDatabaseCommonStatusFactory DatabaseCommonStatusFactory { get; }
        private TimeProvider TimeProvider { get; }

        /// <summary>
        /// 一括用遅延読み込みモードか。
        /// </summary>
        /// <remarks>
        /// <para>設定画面が遅い(#634)対応。</para>
        /// </remarks>
        internal bool IsLazyLoad
        {
            get => this._isLazyLoad;
            protected private set => SetProperty(ref this._isLazyLoad, value);
        }

        public string Name { get; set; } = string.Empty;
        public LauncherItemKind Kind { get; protected private set; }
        public bool IsEnabledCommandLauncher { get; set; }

        public IconData IconData { get; set; } = new IconData();
        public string Comment { get; set; } = string.Empty;

        public ObservableCollection<string> TagItems { get; } = new ObservableCollection<string>();
        public BadgeData Badge { get; set; } = BadgeData.CreateEmpty();
        private bool IsSaved { get; set; }

        #region file

        public LauncherFileData? File { get; private set; }
        public ObservableCollection<LauncherEnvironmentVariableData>? EnvironmentVariableItems { get; private set; }
        public LauncherRedoData? Redo { get; private set; }

        #endregion

        #region storeapp

        public LauncherStoreAppData? StoreApp { get; private set; }

        #endregion

        #region addon

        public bool LauncherItemSupportedPreferences { get; private set; }
        private IPlugin? LauncherItemPlugin { get; set; }
        private ILauncherItemExtension? LauncherItemExtension { get; set; }
        private ILauncherItemPreferences? LauncherItemPreferences { get; set; }

        #endregion

        #region separator

        public LauncherSeparatorData? Separator { get; private set; }

        #endregion

        #endregion

        #region function

        private void LoadBadgeCore(IDatabaseContext context)
        {
            var daoFactory = new AppDaoFactory(context, DatabaseStatementLoader, LoggerFactory);
            var launcherBadgesEntityDao = daoFactory.Create<LauncherBadgesEntityDao>();
            Badge = launcherBadgesEntityDao.SelectLauncherBadge(LauncherItemId) ?? BadgeData.CreateEmpty();
        }

        protected void LoadBadge()
        {
            using(var context = MainDatabaseBarrier.WaitRead()) {
                LoadBadgeCore(context);
            }
        }

        private void LoadFileCore(IDatabaseContext context)
        {
            Debug.Assert(Kind == LauncherItemKind.File);

            var daoFactory = new AppDaoFactory(context, DatabaseStatementLoader, LoggerFactory);

            var launcherFilesEntityDao = daoFactory.Create<LauncherFilesEntityDao>();
            File = launcherFilesEntityDao.SelectFile(LauncherItemId);

            var launcherEnvVarsEntityDao = daoFactory.Create<LauncherEnvVarsEntityDao>();
            var environmentVariableItems = launcherEnvVarsEntityDao.SelectEnvVarItems(LauncherItemId);
            EnvironmentVariableItems = new ObservableCollection<LauncherEnvironmentVariableData>(environmentVariableItems);

            var launcherRedoItemsEntityDao = daoFactory.Create<LauncherRedoItemsEntityDao>();
            if(launcherRedoItemsEntityDao.SelectExistsLauncherRedoItem(LauncherItemId)) {
                var redoData = launcherRedoItemsEntityDao.SelectLauncherRedoItem(LauncherItemId);
                var launcherRedoSuccessExitCodesEntityDao = daoFactory.Create<LauncherRedoSuccessExitCodesEntityDao>();
                var exitCodes = launcherRedoSuccessExitCodesEntityDao.SelectRedoSuccessExitCodes(LauncherItemId);
                redoData.SuccessExitCodes.SetRange(exitCodes);
                Redo = redoData;
            } else {
                Redo = LauncherRedoData.GetDisable();
            }
        }

        protected void LoadFile()
        {
            using(var context = MainDatabaseBarrier.WaitRead()) {
                LoadFileCore(context);
            }
        }

        private void LoadAddonCore(IDatabaseContextPack databaseContextPack)
        {
            Debug.Assert(Kind == LauncherItemKind.Addon);
            Debug.Assert(LauncherItemPlugin == null);
            Debug.Assert(LauncherItemExtension == null);
            Debug.Assert(LauncherItemPreferences == null);

            var daoFactory = new AppDaoFactory(databaseContextPack.Main, DatabaseStatementLoader, LoggerFactory);

            var launcherAddonsEntityDao = daoFactory.Create<LauncherAddonsEntityDao>();
            var pluginId = launcherAddonsEntityDao.SelectAddonPluginId(LauncherItemId);

            if(!LauncherItemAddonFinder.Exists(pluginId)) {
                Logger.LogError("ランチャーアイテムアドオンが存在しない: {PluginId}", pluginId);
                return;
            }
            LauncherItemPlugin = LauncherItemAddonFinder.GetPlugin(pluginId);

            LauncherItemExtension = LauncherItemAddonFinder.Find(LauncherItemId, pluginId);
            LauncherItemSupportedPreferences = LauncherItemExtension.SupportedPreferences;
            if(!LauncherItemSupportedPreferences) {
                Logger.LogInformation("{PluginIdentifiers} はアドオン設定をサポートしていない", LauncherItemPlugin.PluginInformation.PluginIdentifiers);
                return;
            }

            using(var context = LauncherItemAddonContextFactory.CreateContext(LauncherItemPlugin.PluginInformation, LauncherItemId, databaseContextPack, true)) {
                LauncherItemPreferences = LauncherItemExtension.CreatePreferences(context);
            }
        }

        protected void LoadAddon()
        {
            using var pack = PersistenceHelper.WaitReadPack(MainDatabaseBarrier, LargeDatabaseBarrier, TemporaryDatabaseBarrier, DatabaseCommonStatusFactory.CreateCurrentAccount());
            LoadAddonCore(pack);
        }

        private void LoadSeparatorCore(IDatabaseContext context)
        {
            Debug.Assert(Kind == LauncherItemKind.Separator);

            var daoFactory = new AppDaoFactory(context, DatabaseStatementLoader, LoggerFactory);

            var launcherSeparatorsEntityDao = daoFactory.Create<LauncherSeparatorsEntityDao>();
            Separator = launcherSeparatorsEntityDao.SelectSeparator(LauncherItemId);
        }

        protected void LoadSeparator()
        {
            using var pack = PersistenceHelper.WaitReadPack(MainDatabaseBarrier, LargeDatabaseBarrier, TemporaryDatabaseBarrier, DatabaseCommonStatusFactory.CreateCurrentAccount());
            LoadSeparatorCore(pack.Main);
        }

        internal UserControl BeginLauncherItemPreferences()
        {
            Debug.Assert(LauncherItemPlugin != null);
            Debug.Assert(LauncherItemSupportedPreferences);
            Debug.Assert(LauncherItemPreferences != null);

            using var pack = PersistenceHelper.WaitReadPack(MainDatabaseBarrier, LargeDatabaseBarrier, TemporaryDatabaseBarrier, DatabaseCommonStatusFactory.CreateCurrentAccount());
            using(var context = LauncherItemAddonContextFactory.CreatePreferencesLoadContext(LauncherItemPlugin.PluginInformation, LauncherItemId, pack)) {
                return LauncherItemPreferences.BeginPreferences(context);
            }
        }

        internal bool CheckLauncherItemPreferences()
        {
            Debug.Assert(LauncherItemPlugin != null);
            Debug.Assert(LauncherItemSupportedPreferences);
            Debug.Assert(LauncherItemPreferences != null);

            using var pack = PersistenceHelper.WaitReadPack(MainDatabaseBarrier, LargeDatabaseBarrier, TemporaryDatabaseBarrier, DatabaseCommonStatusFactory.CreateCurrentAccount());
            using(var context = LauncherItemAddonContextFactory.CreatePreferencesCheckContext(LauncherItemPlugin.PluginInformation, LauncherItemId, pack)) {
                LauncherItemPreferences.CheckPreferences(context);
                return context.HasError;
            }
        }

        internal void SaveLauncherPreferences(IDatabaseContextPack databaseContextPack)
        {
            Debug.Assert(LauncherItemPlugin != null);
            Debug.Assert(LauncherItemSupportedPreferences);
            Debug.Assert(LauncherItemPreferences != null);

            using(var context = LauncherItemAddonContextFactory.CreatePreferencesSaveContext(LauncherItemPlugin.PluginInformation, LauncherItemId, databaseContextPack)) {
                LauncherItemPreferences.SavePreferences(context);
                IsSaved = true;
            }
        }

        internal void EndLauncherPreferences()
        {
            Debug.Assert(LauncherItemPlugin != null);
            Debug.Assert(LauncherItemSupportedPreferences);
            Debug.Assert(LauncherItemPreferences != null);

            using(var context = LauncherItemAddonContextFactory.CreatePreferencesEndContext(LauncherItemPlugin.PluginInformation, LauncherItemId)) {
                context.IsSaved = IsSaved;
                LauncherItemPreferences.EndPreferences(context);
            }
        }

        internal string GetLauncherItemPluginHeader()
        {
            if(LauncherItemPlugin is null) {
                return Properties.Resources.String_LauncherItemCustomizeControl_UnloadedPlugin_Header;
            }

            if(LauncherItemSupportedPreferences) {
                Debug.Assert(LauncherItemPreferences != null);
            }

            //TODO: なんかこう、ヘッダ名のために仰々しいなぁ XAML でプラグインID薄くしたいし。。。
            return LauncherItemPlugin.PluginInformation.PluginIdentifiers.ToString()!;
        }

        private void LoadLauncherItem()
        {
            ThrowIfDisposed();

            using var pack = PersistenceHelper.WaitReadPack(MainDatabaseBarrier, LargeDatabaseBarrier, TemporaryDatabaseBarrier, DatabaseCommonStatusFactory.CreateCurrentAccount());

            var daoFactory = new AppDaoFactory(pack.Main, DatabaseStatementLoader, LoggerFactory);

            var launcherItemsDao = daoFactory.Create<LauncherItemsEntityDao>();
            var launcherItemData = launcherItemsDao.SelectLauncherItem(LauncherItemId);

            Name = launcherItemData.Name;
            Kind = launcherItemData.Kind;
            IconData = launcherItemData.Icon;
            IsEnabledCommandLauncher = launcherItemData.IsEnabledCommandLauncher;
            Comment = launcherItemData.Comment;

            var launcherTagsEntityDao = daoFactory.Create<LauncherTagsEntityDao>();
            var tagItems = launcherTagsEntityDao.SelectTags(LauncherItemId);
            TagItems.SetRange(tagItems);

            LoadBadgeCore(pack.Main);

            switch(Kind) {
                case LauncherItemKind.File: {
                        LoadFileCore(pack.Main);
                    }
                    break;

                case LauncherItemKind.StoreApp: {
                        var launcherStoreAppsEntityDao = daoFactory.Create<LauncherStoreAppsEntityDao>();
                        StoreApp = launcherStoreAppsEntityDao.SelectStoreApp(LauncherItemId);
                    }
                    break;

                case LauncherItemKind.Addon: {
                        LoadAddonCore(pack);
                    }
                    break;

                case LauncherItemKind.Separator: {
                        LoadSeparatorCore(pack.Main);
                    }
                    break;

                default:
                    throw new NotImplementedException();
            }
        }

        /// <summary>
        /// アイコンが変更されたか。
        /// </summary>
        /// <param name="iconData"></param>
        /// <param name="kindIconValue">種別により異なる生アイコン情報。</param>
        /// <returns>真: アイコンが変更された。</returns>
        private bool CheckIconChanged(LauncherIconData currentFileIcon, IReadOnlyIconData iconData, string kindIconValue)
        {
            switch(Kind) {
                case LauncherItemKind.File: {
                        if(!PathUtility.IsEquals(currentFileIcon.Icon.Path, iconData.Path)) {
                            return true;
                        }
                        if(currentFileIcon.Icon.Index != iconData.Index) {
                            return true;
                        }

                        if(!PathUtility.IsEquals(currentFileIcon.Path.Path, kindIconValue)) {
                            return true;
                        }

                        return false;
                    }

                default:
                    throw new NotImplementedException();
            }
        }

        /// <summary>
        /// アイテム保存。
        /// </summary>
        /// <param name="commandsPack"></param>
        /// <returns>アイコンの削除が必要か。</returns>
        public bool SaveItem(IDatabaseContextPack commandsPack)
        {
            ThrowIfDisposed();

            var itemData = new LauncherItemData() {
                LauncherItemId = LauncherItemId,
                Kind = Kind,
                Name = Name,
                IsEnabledCommandLauncher = IsEnabledCommandLauncher,
                Comment = Comment,
                Icon = new IconData() {
                    Path = IconData.Path,
                    Index = IconData.Index,
                },
            };

            var iconChangedResult = false;

            var daoFactory = new AppDaoFactory(commandsPack.Main, DatabaseStatementLoader, LoggerFactory);

            var launcherItemsEntityDao = daoFactory.Create<LauncherItemsEntityDao>();
            var launcherTagsEntityDao = daoFactory.Create<LauncherTagsEntityDao>();
            var launcherBadgesEntityDao = daoFactory.Create<LauncherBadgesEntityDao>();

            var launcherItemDomainDao = daoFactory.Create<LauncherItemDomainDao>();
            var currentFileIcon = launcherItemDomainDao.SelectFileIcon(LauncherItemId);

            launcherItemsEntityDao.UpdateCustomizeLauncherItem(itemData, commandsPack.CommonStatus);

            var currentBadge = launcherBadgesEntityDao.SelectLauncherBadge(LauncherItemId);
            if(currentBadge is null) {
                if(Badge != BadgeData.CreateEmpty()) {
                    launcherBadgesEntityDao.InsertLauncherBadge(itemData.LauncherItemId, Badge, commandsPack.CommonStatus);
                }
            } else {
                launcherBadgesEntityDao.UpdateLauncherBadge(itemData.LauncherItemId, Badge, commandsPack.CommonStatus);
            }

            switch(Kind) {
                case LauncherItemKind.File: {
                        Debug.Assert(File != null);
                        Debug.Assert(EnvironmentVariableItems != null);
                        Debug.Assert(Redo != null);

                        iconChangedResult = CheckIconChanged(currentFileIcon, itemData.Icon, File.Path);

                        var launcherFilesEntityDao = daoFactory.Create<LauncherFilesEntityDao>();
                        var launcherMergeEnvVarsEntityDao = daoFactory.Create<LauncherEnvVarsEntityDao>();
                        var launcherRedoItemsEntityDao = daoFactory.Create<LauncherRedoItemsEntityDao>();
                        var launcherRedoSuccessExitCodesEntityDao = daoFactory.Create<LauncherRedoSuccessExitCodesEntityDao>();

                        launcherFilesEntityDao.UpdateCustomizeLauncherFile(itemData.LauncherItemId, File, File, commandsPack.CommonStatus);
                        launcherRedoItemsEntityDao.UpdateRedoItem(itemData.LauncherItemId, Redo, commandsPack.CommonStatus);

                        launcherRedoSuccessExitCodesEntityDao.DeleteSuccessExitCodes(itemData.LauncherItemId);
                        launcherRedoSuccessExitCodesEntityDao.InsertSuccessExitCodes(itemData.LauncherItemId, Redo.SuccessExitCodes, commandsPack.CommonStatus);

                        launcherMergeEnvVarsEntityDao.DeleteEnvVarItemsByLauncherItemId(itemData.LauncherItemId);
                        launcherMergeEnvVarsEntityDao.InsertEnvVarItems(itemData.LauncherItemId, EnvironmentVariableItems, commandsPack.CommonStatus);
                    }
                    break;

                case LauncherItemKind.StoreApp: {
                        Debug.Assert(StoreApp != null);

                        var launcherStoreAppsEntityDao = daoFactory.Create<LauncherStoreAppsEntityDao>();
                        launcherStoreAppsEntityDao.UpdateStoreApp(itemData.LauncherItemId, StoreApp, commandsPack.CommonStatus);
                    }
                    break;

                case LauncherItemKind.Addon: {
                        if(LauncherItemPlugin is null) {
                            Logger.LogWarning("読み込めてないプラグインはプラグイン設定箇所スキップ");
                            break;
                        }
                        if(LauncherItemSupportedPreferences) {
                            Debug.Assert(LauncherItemExtension is not null);
                            Debug.Assert(LauncherItemPreferences is not null);

                            SaveLauncherPreferences(commandsPack);
                        }
                    }
                    break;

                case LauncherItemKind.Separator: {
                        Debug.Assert(Separator != null);

                        var launcherSeparatorsEntityDao = daoFactory.Create<LauncherSeparatorsEntityDao>();

                        var data = new LauncherSeparatorData() {
                            Kind = Separator.Kind,
                            Width = Separator.Width,
                        };

                        launcherSeparatorsEntityDao.UpdateSeparator(itemData.LauncherItemId, data, commandsPack.CommonStatus);
                    }
                    break;

                default:
                    throw new NotImplementedException();
            }

            launcherTagsEntityDao.DeleteTagByLauncherItemId(itemData.LauncherItemId);
            var tagItems = TagItems
                .Where(a => !string.IsNullOrEmpty(a))
                .Select(a => a.Trim())
                .Distinct()
                .ToArray()
            ;
            launcherTagsEntityDao.InsertTags(itemData.LauncherItemId, tagItems, commandsPack.CommonStatus);

            return iconChangedResult;
        }

        public void ClearIcon(IDatabaseContext context)
        {
            ThrowIfDisposed();

            var daoFactory = new AppDaoFactory(context, DatabaseStatementLoader, LoggerFactory);

            var launcherItemIconsEntityDao = daoFactory.Create<LauncherItemIconsEntityDao>();
            launcherItemIconsEntityDao.DeleteAllSizeImageBinary(LauncherItemId);
        }

        public void Save()
        {
            ThrowIfDisposed();

            bool needToIconClear;

            using(var pack = PersistenceHelper.WaitWritePack(MainDatabaseBarrier, LargeDatabaseBarrier, TemporaryDatabaseBarrier, DatabaseCommonStatusFactory.CreateCurrentAccount())) {
                needToIconClear = SaveItem(pack);
                pack.Commit();
            }
            if(needToIconClear) {
                using(var context = LargeDatabaseBarrier.WaitWrite()) {
                    ClearIcon(context);
                    context.Commit();
                }
            }
        }

        public LauncherIconFactory CreateLauncherIconFactory()
        {
            return new LauncherIconFactory(LauncherItemId, Kind, LauncherItemAddonFinder, MainDatabaseBarrier, LargeDatabaseBarrier, DatabaseStatementLoader, EnvironmentPathExecuteFileCache, DatabaseCommonStatusFactory, TimeProvider, LoggerFactory);
        }

        #endregion

        #region ElementBase

        protected override Task InitializeCoreAsync(CancellationToken cancellationToken)
        {
            if(IsLazyLoad) {
                return Task.CompletedTask;
            }

            LoadLauncherItem();
            return Task.CompletedTask;
        }

        protected override void Dispose(bool disposing)
        {
            if(!IsDisposed) {
                if(disposing) {
                    TagItems.Clear();

                    if(LauncherItemPreferences != null) {
                        EndLauncherPreferences();
                    }
                }
            }

            base.Dispose(disposing);
        }

        #endregion

        #region ILauncherItemId

        public LauncherItemId LauncherItemId { get; }

        #endregion
    }
}
