using System.Collections.Generic;
using ContentTypeTextNet.Pe.Library.Database;
using Microsoft.Extensions.Logging;

namespace ContentTypeTextNet.Pe.Main.Models.Database.Adjust
{
    public abstract class AdjustBase
    {
        protected AdjustBase(IDatabaseStatementLoader statementLoader, IDatabaseCommonStatusFactory databaseCommonStatusFactory, ILoggerFactory loggerFactory)
        {
            StatementLoader = statementLoader;
            Logger = loggerFactory.CreateLogger(GetType());
            DatabaseCommonStatusFactory = databaseCommonStatusFactory;

            var commonStatus = DatabaseCommonStatusFactory.CreateCurrentAccount();
            AdjustCommonDtoSource = commonStatus.CreateCommonDtoMapping();
        }

        #region property

        protected IDatabaseStatementLoader StatementLoader { get; }
        protected IDatabaseCommonStatusFactory DatabaseCommonStatusFactory { get; }
        protected ILogger Logger { get; }

        private IDictionary<string, object> AdjustCommonDtoSource { get; }

        #endregion

        #region function

        protected IDictionary<string, object> GetCommonDto()
        {
            return new Dictionary<string, object>(AdjustCommonDtoSource);
        }

        protected abstract void AdjustCore(IDatabaseContext context);

        public void Adjust(IDatabaseContext context)
        {
            AdjustCore(context);
        }

        #endregion
    }
}
