using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using ContentTypeTextNet.Pe.Bridge.Models;
using ContentTypeTextNet.Pe.Bridge.Plugin.Theme;
using ContentTypeTextNet.Pe.Core.ViewModels;
using ContentTypeTextNet.Pe.Main.Models.Applications.Configuration;
using ContentTypeTextNet.Pe.Main.Models.Element.Setting;
using ContentTypeTextNet.Pe.Main.Models.Platform;
using ContentTypeTextNet.Pe.Main.Models.Telemetry;
using ContentTypeTextNet.Pe.Mvvm.Bindings.Collections;
using Microsoft.Extensions.Logging;
using Prism.Commands;

namespace ContentTypeTextNet.Pe.Main.ViewModels.Setting
{
    public class SettingContainerViewModel: ElementViewModelBase<SettingContainerElement>, IViewLifecycleReceiver
    {
        #region variable

        private ISettingEditorViewModel _selectedEditor;

        #endregion

        public SettingContainerViewModel(SettingContainerElement model, ApplicationConfiguration applicationConfiguration, IGeneralTheme generalTheme, IUserTracker userTracker, IImageLoader imageLoader, IContextDispatcher contextDispatcher, EnvironmentPathExecuteFileCache environmentPathExecuteFileCache, TimeProvider timeProvider, ILoggerFactory loggerFactory)
            : base(model, userTracker, contextDispatcher, loggerFactory)
        {
            GeneralTheme = generalTheme;

            AllLauncherItemCollection = new ModelViewModelObservableCollectionManager<LauncherItemSettingEditorElement, LauncherItemSettingEditorViewModel>(Model.AllLauncherItems, new ModelViewModelObservableCollectionOptions<LauncherItemSettingEditorElement, LauncherItemSettingEditorViewModel>() {
                ToViewModel = m => new LauncherItemSettingEditorViewModel(m, ContextDispatcher, environmentPathExecuteFileCache, timeProvider, LoggerFactory),
            });
            AllLauncherGroupCollection = new ModelViewModelObservableCollectionManager<LauncherGroupSettingEditorElement, LauncherGroupSettingEditorViewModel>(Model.AllLauncherGroups, new ModelViewModelObservableCollectionOptions<LauncherGroupSettingEditorElement, LauncherGroupSettingEditorViewModel>() {
                ToViewModel = m => new LauncherGroupSettingEditorViewModel(m, AllLauncherItemCollection, ContextDispatcher, LoggerFactory),
            });

            GeneralSettingEditor = new GeneralsSettingEditorViewModel(Model.GeneralsSettingEditor, applicationConfiguration, generalTheme, imageLoader, ContextDispatcher, LoggerFactory);
            LauncherItemsSettingEditor = new LauncherItemsSettingEditorViewModel(Model.LauncherItemsSettingEditor, AllLauncherItemCollection, ContextDispatcher, LoggerFactory);
            LauncherGroupsSettingEditor = new LauncherGroupsSettingEditorViewModel(Model.LauncherGroupsSettingEditor, AllLauncherItemCollection, AllLauncherGroupCollection, ContextDispatcher, LoggerFactory);
            LauncherToolbarsSettingEditor = new LauncherToolbarsSettingEditorViewModel(Model.LauncherToolbarsSettingEditor, AllLauncherGroupCollection, generalTheme, ContextDispatcher, LoggerFactory);
            KeyboardSettingEditor = new KeyboardSettingEditorViewModel(Model.KeyboardSettingEditor, AllLauncherItemCollection, ContextDispatcher, LoggerFactory);
            PluginsSettingEditor = new PluginsSettingEditorViewModel(Model.PluginsSettingEditor, imageLoader, ContextDispatcher, LoggerFactory);

            EditorItems = new List<ISettingEditorViewModel>() {
                GeneralSettingEditor,
                LauncherItemsSettingEditor,
                LauncherGroupsSettingEditor,
                LauncherToolbarsSettingEditor,
                KeyboardSettingEditor,
                PluginsSettingEditor,
            };
            //#if DEBUG
            //            this._selectedEditor = PluginsSettingEditor;
            //#else
            //            this._selectedEditor = GeneralSettingEditor;
            //#endif
            this._selectedEditor = GeneralSettingEditor;
        }

        #region property

        private IGeneralTheme GeneralTheme { get; }

        public RequestSender CloseRequest { get; } = new RequestSender();

        [IgnoreValidation]
        public ModelViewModelObservableCollectionManager<LauncherItemSettingEditorElement, LauncherItemSettingEditorViewModel> AllLauncherItemCollection { get; }
        [IgnoreValidation]
        public ModelViewModelObservableCollectionManager<LauncherGroupSettingEditorElement, LauncherGroupSettingEditorViewModel> AllLauncherGroupCollection { get; }

        [IgnoreValidation]
        public IReadOnlyList<ISettingEditorViewModel> EditorItems { get; }

        [IgnoreValidation]
        public ISettingEditorViewModel SelectedEditor
        {
            get => this._selectedEditor;
            set
            {
                var prev = this._selectedEditor;
                SetProperty(ref this._selectedEditor, value);
                if(this._selectedEditor != null) {
                    this._selectedEditor.LoadAsync(CancellationToken.None);
                }
            }
        }

        public GeneralsSettingEditorViewModel GeneralSettingEditor { get; }
        public LauncherItemsSettingEditorViewModel LauncherItemsSettingEditor { get; }
        public LauncherGroupsSettingEditorViewModel LauncherGroupsSettingEditor { get; }
        public LauncherToolbarsSettingEditorViewModel LauncherToolbarsSettingEditor { get; }
        public KeyboardSettingEditorViewModel KeyboardSettingEditor { get; }
        public PluginsSettingEditorViewModel PluginsSettingEditor { get; }

        #endregion

        #region command

        private ICommand? _SubmitCommand;
        public ICommand SubmitCommand => this._SubmitCommand ??= new DelegateCommand(
            () => {
                if(Validate()) {
                    foreach(var editor in EditorItems) {
                        editor.Flush();
                    }
                    Model.Save();
                    CloseRequest.Send();
                }
            }
        );

        #endregion

        #region function
        #endregion

        #region IViewLifecycleReceiver

        public Task ReceiveViewInitializedAsync(Window window, CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        public Task ReceiveViewLoadedAsync(Window window, CancellationToken cancellationToken)
        {
            RaisePropertyChanged(nameof(SelectedEditor));
            SelectedEditor.LoadAsync(cancellationToken);

            return Task.CompletedTask;
        }

        public void ReceiveViewUserClosing(Window window, CancelEventArgs e)
        { }

        public void ReceiveViewClosing(Window window, CancelEventArgs e)
        { }

        public Task ReceiveViewClosedAsync(Window window, bool isUserOperation, CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        #endregion

        #region ElementViewModelBase

        protected override void Dispose(bool disposing)
        {
            if(!IsDisposed) {
                if(disposing) {
                    foreach(var editor in EditorItems) {
                        editor.Dispose();
                    }

                    foreach(var item in AllLauncherGroupCollection.ViewModels) {
                        item.Dispose();
                    }
                    AllLauncherGroupCollection.Dispose();

                    foreach(var item in AllLauncherItemCollection.ViewModels) {
                        item.Dispose();
                    }
                    AllLauncherItemCollection.Dispose();
                }
            }

            base.Dispose(disposing);
        }

        #endregion
    }
}
