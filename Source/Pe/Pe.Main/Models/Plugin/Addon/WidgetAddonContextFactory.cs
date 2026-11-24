using ContentTypeTextNet.Pe.Bridge.Plugin;
using ContentTypeTextNet.Pe.Main.Models.Manager;
using ContentTypeTextNet.Pe.Library.Database;
using ContentTypeTextNet.Pe.Main.Models.Database;
using Microsoft.Extensions.Logging;
using ContentTypeTextNet.Pe.Main.Models.Applications;

namespace ContentTypeTextNet.Pe.Main.Models.Plugin.Addon
{
    public class WidgetAddonContextFactory: PluginContextFactoryBase
    {
        public WidgetAddonContextFactory(IDatabaseBarrierPack databaseBarrierPack, IDatabaseDelayWriterPack databaseDelayWriterPack, IDatabaseStatementLoader databaseStatementLoader, EnvironmentParameters environmentParameters, IUserAgentManager userAgentManager, IDatabaseCommonStatusFactory databaseCommonStatusFactory, ILoggerFactory loggerFactory)
            : base(databaseBarrierPack, databaseDelayWriterPack, databaseStatementLoader, environmentParameters, userAgentManager, databaseCommonStatusFactory, loggerFactory)
        { }

        #region function


        public WidgetAddonCreateContext CreateCreateContext(IPluginInformation pluginInformation, IDatabaseContextPack databaseContextPack)
        {
            var pluginStorage = CreatePluginStorage(pluginInformation, databaseContextPack, true);
            return new WidgetAddonCreateContext(pluginInformation.PluginIdentifiers, pluginStorage);
        }

        public WidgetAddonClosedContext CreateClosedContext(IPluginInformation pluginInformation, IDatabaseContextPack databaseContextPack)
        {
            var pluginStorage = CreatePluginStorage(pluginInformation, databaseContextPack, false);
            return new WidgetAddonClosedContext(pluginInformation.PluginIdentifiers, pluginStorage);
        }

        #endregion

        #region PluginContextFactoryBase

        protected override string BaseDirectoryName => WidgetDirectoryName;

        #endregion
    }
}
