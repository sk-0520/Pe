using System;
using System.Diagnostics;
using System.Reflection;
using ContentTypeTextNet.Pe.Bridge.Plugin;
using ContentTypeTextNet.Pe.Library.Provider;
using ContentTypeTextNet.Pe.Main.Models.Data;

namespace ContentTypeTextNet.Pe.Main.Models.Database
{
    internal class DatabaseCommonStatusFactory: IDatabaseCommonStatusFactory
    {
        public DatabaseCommonStatusFactory(EnvironmentProvider environmentProvider, TimeProvider timeProvider)
        {
            EnvironmentProvider = environmentProvider;
            TimeProvider = timeProvider;
        }

        #region property

        private EnvironmentProvider EnvironmentProvider { get; }
        private TimeProvider TimeProvider { get; }
        private (string name, Version version) Application { get; } = GetApplication();

        #endregion

        #region function

        private static (string name, Version version) GetApplication()
        {
            var assembly = Assembly.GetExecutingAssembly();
            var assemblyName = assembly.GetName();

            Debug.Assert(assemblyName.Name != null);
            Debug.Assert(assemblyName.Version != null);

            return (assemblyName.Name, assemblyName.Version);
        }

        #endregion

        #region IDatabaseCommonStatusFactory

        public IDatabaseCommonStatus CreateCurrentAccount()
        {
            return new DatabaseCommonStatus(TimeProvider) {
                Account = EnvironmentProvider.UserName,
                ProgramName = Application.name,
                ProgramVersion = Application.version,
            };
        }

        public IDatabaseCommonStatus CreatePluginAccount(IPluginIdentifiers pluginIdentifiers, IPluginVersions pluginVersions)
        {
            return new DatabaseCommonStatus(TimeProvider) {
                Account = EnvironmentProvider.UserName,
                ProgramName = pluginIdentifiers.PluginName,
                ProgramVersion = pluginVersions.PluginVersion,
            };
        }

        public IDatabaseCommonStatus CreatePluginAccount(IPluginInformation pluginInformation) => CreatePluginAccount(pluginInformation.PluginIdentifiers, pluginInformation.PluginVersions);

        #endregion
    }
}
