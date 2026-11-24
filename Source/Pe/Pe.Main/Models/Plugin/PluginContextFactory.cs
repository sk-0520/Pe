using ContentTypeTextNet.Pe.Bridge.Plugin;
using ContentTypeTextNet.Pe.Main.Models.Manager;
using ContentTypeTextNet.Pe.Library.Database;
using ContentTypeTextNet.Pe.Main.Models.Database;
using Microsoft.Extensions.Logging;
using ContentTypeTextNet.Pe.Main.Models.Applications;

namespace ContentTypeTextNet.Pe.Main.Models.Plugin
{
    public class PluginContextFactory: PluginContextFactoryBase
    {
        public PluginContextFactory(IDatabaseBarrierPack databaseBarrierPack, IDatabaseDelayWriterPack databaseDelayWriterPack, IDatabaseStatementLoader databaseStatementLoader, EnvironmentParameters environmentParameters, IUserAgentManager userAgentManager, IDatabaseCommonStatusFactory databaseCommonStatusFactory, ILoggerFactory loggerFactory)
            : base(databaseBarrierPack, databaseDelayWriterPack, databaseStatementLoader, environmentParameters, userAgentManager, databaseCommonStatusFactory, loggerFactory)
        { }

        #region property


        #endregion

        #region function

        public PluginInitializeContext CreateInitializeContext(IPluginInformation pluginInformation, IDatabaseContextPack databaseContextPack)
        {
            var pluginStorage = CreatePluginStorage(pluginInformation, databaseContextPack, true);
            return new PluginInitializeContext(pluginInformation.PluginIdentifiers, pluginStorage);
        }

        public PluginFinalizeContext CreateFinalizeContext(IPluginInformation pluginInformation, IDatabaseContextPack databaseContextPack)
        {
            var pluginStorage = CreatePluginStorage(pluginInformation, databaseContextPack, false);
            return new PluginFinalizeContext(pluginInformation.PluginIdentifiers, pluginStorage);
        }

        public PluginLoadContext CreateLoadContext(IPluginInformation pluginInformation, IDatabaseContextPack databaseContextPack)
        {
            var pluginStorage = CreatePluginStorage(pluginInformation, databaseContextPack, true);
            return new PluginLoadContext(pluginInformation.PluginIdentifiers, pluginStorage);
        }

        public PluginUnloadContext CreateUnloadContext(IPluginInformation pluginInformation, IDatabaseContextPack databaseContextPack)
        {
            var pluginStorage = CreatePluginStorage(pluginInformation, databaseContextPack, false);
            return new PluginUnloadContext(pluginInformation.PluginIdentifiers, pluginStorage);
        }

        #endregion

        #region PluginContextFactoryBase

        protected override string BaseDirectoryName => CommonDirectoryName;

        #endregion
    }
}
