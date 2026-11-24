using ContentTypeTextNet.Pe.Bridge.Plugin;
using ContentTypeTextNet.Pe.Main.Models.Data;

namespace ContentTypeTextNet.Pe.Main.Models.Database
{
    public interface IDatabaseCommonStatusFactory
    {
        #region function

        IDatabaseCommonStatus CreateCurrentAccount();
        IDatabaseCommonStatus CreatePluginAccount(IPluginIdentifiers pluginIdentifiers, IPluginVersions pluginVersions);
        IDatabaseCommonStatus CreatePluginAccount(IPluginInformation pluginInformation) => CreatePluginAccount(pluginInformation.PluginIdentifiers, pluginInformation.PluginVersions);

        #endregion
    }
}
