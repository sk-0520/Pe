using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using ContentTypeTextNet.Pe.Bridge.Models.Data;
using ContentTypeTextNet.Pe.Library.Common.Linq;
using ContentTypeTextNet.Pe.Library.Database;
using ContentTypeTextNet.Pe.Main.Models.Applications;
using ContentTypeTextNet.Pe.Main.Models.Applications.Database;
using ContentTypeTextNet.Pe.Main.Models.Data;
using ContentTypeTextNet.Pe.Main.Models.Database;
using ContentTypeTextNet.Pe.Main.Models.Database.Dao.Entity;
using ContentTypeTextNet.Pe.Main.Models.Element.LauncherGroup;
using ContentTypeTextNet.Pe.Main.Models.Launcher;
using ContentTypeTextNet.Pe.Main.Models.Logic;
using Microsoft.Extensions.Logging;

namespace ContentTypeTextNet.Pe.Main.Models.Element.Setting
{
    public class LauncherGroupSettingEditorElement: ElementBase, ILauncherGroupId
    {
        public LauncherGroupSettingEditorElement(LauncherGroupId launcherGroupId, IMainDatabaseBarrier mainDatabaseBarrier, IDatabaseStatementLoader statementLoader, IIdFactory idFactory, IDatabaseCommonStatusFactory databaseCommonStatusFactory, ILoggerFactory loggerFactory)
            : base(loggerFactory)
        {
            LauncherGroupId = launcherGroupId;

            MainDatabaseBarrier = mainDatabaseBarrier;
            DatabaseStatementLoader = statementLoader;
            IdFactory = idFactory;
            DatabaseCommonStatusFactory = databaseCommonStatusFactory;
        }

        #region property

        private IMainDatabaseBarrier MainDatabaseBarrier { get; }
        private IDatabaseStatementLoader DatabaseStatementLoader { get; }
        private IIdFactory IdFactory { get; }
        private IDatabaseCommonStatusFactory DatabaseCommonStatusFactory { get; }

        public string Name { get; set; } = string.Empty;
        public LauncherGroupKind Kind { get; set; }
        public LauncherGroupImageName ImageName { get; set; }
        public Color ImageColor { get; set; }
        public long Sequence { get; set; }

        public ObservableCollection<LauncherItemId> LauncherItems { get; } = new ObservableCollection<LauncherItemId>();

        #endregion

        #region function

        public void InsertLauncherItemId(int index, LauncherItemId launcherItemId)
        {
            LauncherItems.Insert(index, launcherItemId);
        }

        public void MoveLauncherItemId(int startIndex, int insertIndex)
        {
            var item = LauncherItems[startIndex];
            LauncherItems.RemoveAt(startIndex);
            LauncherItems.Insert(insertIndex, item);
        }

        public void RemoveLauncherItemAt(int index)
        {
            LauncherItems.RemoveAt(index);
        }

        public void Save(IDatabaseContextPack pack)
        {
            ThrowIfDisposed();

            var daoFactory = new AppDaoFactory(pack.Main, DatabaseStatementLoader, LoggerFactory);

            var launcherGroupData = new LauncherGroupData() {
                LauncherGroupId = LauncherGroupId,
                Kind = Kind,
                Name = Name,
                ImageName = ImageName,
                ImageColor = ImageColor,
                Sequence = Sequence
            };
            // 存在しないランチャーアイテムは保存対象外とする
            var launcherItemsEntityDao = daoFactory.Create<LauncherItemsEntityDao>();
            var launcherItemIds = LauncherItems
                // こんなとこでSQL発行するとか業務じゃむり
                .Where(i => launcherItemsEntityDao.SelectExistsLauncherItem(i))
                .ToArray()
            ;

            var launcherFactory = new LauncherFactory(IdFactory, LoggerFactory);

            var launcherGroupsEntityDao = daoFactory.Create<LauncherGroupsEntityDao>();
            launcherGroupsEntityDao.UpdateGroup(launcherGroupData, DatabaseCommonStatusFactory.CreateCurrentAccount());

            var launcherGroupItemsDao = daoFactory.Create<LauncherGroupItemsEntityDao>();
            launcherGroupItemsDao.DeleteGroupItemsByLauncherGroupId(LauncherGroupId);

            var currentMaxSequence = launcherGroupItemsDao.SelectMaxSequence(LauncherGroupId);
            launcherGroupItemsDao.InsertNewItems(LauncherGroupId, launcherItemIds, currentMaxSequence + launcherFactory.GroupItemsStep, launcherFactory.GroupItemsStep, DatabaseCommonStatusFactory.CreateCurrentAccount());
        }

        #endregion

        #region ElementBase

        protected override Task InitializeCoreAsync(CancellationToken cancellationToken)
        {
            LauncherGroupData data;
            IEnumerable<LauncherItemId> launcherItemIds;
            using(var context = MainDatabaseBarrier.WaitRead()) {
                var daoFactory = new AppDaoFactory(context, DatabaseStatementLoader, LoggerFactory);
                var launcherGroupsEntityDao = daoFactory.Create<LauncherGroupsEntityDao>();

                data = launcherGroupsEntityDao.SelectLauncherGroup(LauncherGroupId);

                var launcherItemsLoader = new LauncherItemsLoader(context, DatabaseStatementLoader, LoggerFactory);
                launcherItemIds = launcherItemsLoader.LoadLauncherItemIds(LauncherGroupId, data.Kind);
            }

            Name = data.Name;
            Kind = data.Kind;
            ImageName = data.ImageName;
            ImageColor = data.ImageColor;
            Sequence = data.Sequence;
            LauncherItems.SetRange(launcherItemIds);

            return Task.CompletedTask;
        }

        protected override void Dispose(bool disposing)
        {
            if(!IsDisposed) {
                if(disposing) {
                    LauncherItems.Clear();
                }
            }

            base.Dispose(disposing);
        }

        #endregion

        #region ILauncherGroupId

        public LauncherGroupId LauncherGroupId { get; }

        #endregion
    }
}
