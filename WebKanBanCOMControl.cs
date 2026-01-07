using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Newtonsoft.Json;

namespace WebKanBanCOM
{
    /// <summary>
    /// Host object for JavaScript to C# communication.
    /// Exposed to JavaScript via window.chrome.webview.hostObjects.WebKanBanCOMHost
    /// </summary>
    [ComVisible(true)]
    [ClassInterface(ClassInterfaceType.AutoDual)]
    public class WebKanBanCOMHostObject
    {
        private readonly WebKanBanCOMControl _control;

        public WebKanBanCOMHostObject(WebKanBanCOMControl control)
        {
            _control = control;
        }

        /// <summary>
        /// Receives messages from JavaScript
        /// </summary>
        public void ReceiveMessage(string message)
        {
            try
            {
                _control.HandleHostObjectMessage(message);
            }
            catch (Exception ex)
            {
                _control.SetError($"ReceiveMessage error: {ex.Message}");
            }
        }

        /// <summary>
        /// Gets the current board data
        /// </summary>
        public string GetBoardData()
        {
            try
            {
                return _control.GetBoardDataJson();
            }
            catch (Exception ex)
            {
                _control.SetError($"GetBoardData error: {ex.Message}");
                return "{}";
            }
        }
    }

    /// <summary>
    /// WebView2-based Kanban Board COM Control for Clarion.
    /// Features: drag-and-drop cards, priorities, colors, due dates, swimlanes, SQLite persistence.
    /// </summary>
    [ComVisible(true)]
    [ClassInterface(ClassInterfaceType.None)]
    [Guid("27E8E11A-0304-4BE3-BBAE-DC7A44052BD3")]
    [ComSourceInterfaces(typeof(IWebKanBanCOMControlEvents))]
    [ProgId("WebKanBanCOM.WebKanBanCOMControl")]
    public partial class WebKanBanCOMControl : UserControl, IWebKanBanCOMControl
    {
        #region Fields

        private WebView2 _webView;
        private WebKanBanCOMHostObject _hostObject;
        private bool _isReady;
        private string _lastError;
        private string _currentSource;
        private bool _isInitialized;

        // Kanban-specific fields
        private string _databasePath;
        private string _columnsJson;
        private string _cardsJson;
        private string _swimlanesJson;
        private bool _swimlanesEnabled;
        private int _selectedCardId;
        private int _nextCardId;
        private SqliteDataProvider _dataProvider;

        // Multi-board fields
        private string _currentBoardId;
        private string _currentBoardName;
        private List<KanbanBoard> _boards;

        // Internal card storage
        private List<KanbanCard> _cards;
        private List<KanbanColumn> _columns;
        private List<KanbanSwimlane> _swimlanes;
        private List<KanbanLabel> _labels;
        private List<KanbanPriority> _priorities;
        private List<Salesperson> _allSalespeople;
        private List<Salesperson> _boardSalespeople;

        #endregion

        #region Internal Classes

        private class KanbanCard
        {
            public int id { get; set; }
            public string title { get; set; }
            public string column { get; set; }
            public string priority { get; set; }
            public string color { get; set; }
            public string dueDate { get; set; }
            public string swimlane { get; set; }
            public int? salespersonId { get; set; }
            public int order { get; set; }
            public string description { get; set; }
            public List<KanbanLabel> labels { get; set; }

            // Computed property for JavaScript compatibility - returns array of label IDs
            public List<object> labelIds
            {
                get { return labels?.Select(l => (object)l.id).ToList() ?? new List<object>(); }
            }
        }

        private class KanbanLabel
        {
            public string id { get; set; }
            public string name { get; set; }
            public string colorHex { get; set; }
        }

        private class KanbanPriority
        {
            public string id { get; set; }
            public string name { get; set; }
            public string color { get; set; }
            public string bgColor { get; set; }
            public int order { get; set; }
        }

        private class KanbanColumn
        {
            public string id { get; set; }
            public string title { get; set; }
            public int displayOrder { get; set; }
            public int wipLimit { get; set; }         // 0 = unlimited
            public string headerColor { get; set; }
            public string headerTextColor { get; set; }
            public bool isCollapsed { get; set; }
            public string description { get; set; }
            public List<object> automationRules { get; set; }
        }

        private class KanbanSwimlane
        {
            public string id { get; set; }
            public string title { get; set; }
            public string color { get; set; }       // Header background color
            public int displayOrder { get; set; }
            public bool isCollapsed { get; set; }
            public int? salespersonId { get; set; } // Optional link to Salespeople
        }

        private class Salesperson
        {
            public int id { get; set; }
            public string firstName { get; set; }
            public string lastName { get; set; }
            public string name { get; set; }
            public int displayOrder { get; set; }
        }

        private class KanbanBoard
        {
            public string id { get; set; }
            public string name { get; set; }
            public string backgroundColorHex { get; set; }
            public bool isDefault { get; set; }
            public int displayOrder { get; set; }
            public bool swimlanesEnabled { get; set; }
        }

        #endregion

        #region COM Event Delegates

        public delegate void ControlReadyDelegate();
        public delegate void ErrorOccurredDelegate(string errorMessage);
        public delegate void NavigationCompletedDelegate(string url, bool success);
        public delegate void NavigationStartingDelegate(string url);
        public delegate void CardSelectedDelegate(int cardId, string columnId);
        public delegate void CardDoubleClickDelegate(int cardId);
        public delegate void CardMovedDelegate(int cardId, string sourceColumnId, string targetColumnId, int newIndex);
        public delegate void CardAddedDelegate(int cardId, string columnId);
        public delegate void CardRemovedDelegate(int cardId);
        public delegate void CardUpdatedDelegate(int cardId);
        public delegate void BoardLoadedDelegate();
        public delegate void DataSavedDelegate(bool success);
        public delegate void DataLoadedDelegate(bool success, int recordCount);
        public delegate void ColumnAddedDelegate(string columnId);
        public delegate void ColumnRemovedDelegate(string columnId);
        public delegate void ColumnUpdatedDelegate(string columnId);
        public delegate void WipLimitExceededDelegate(string columnId, int currentCount, int limit);
        public delegate void ColumnReorderedHandler(string columnIdsJson);
        public delegate void BoardSwitchedDelegate(string boardId, string boardName);
        public delegate void BoardCreatedDelegate(string boardId, string boardName);
        public delegate void BoardRenamedDelegate(string boardId, string oldName, string newName);
        public delegate void BoardDeletedDelegate(string boardId);
        public delegate void BoardListChangedDelegate(int boardCount);
        public delegate void LabelCreatedDelegate(string labelId, string labelName);
        public delegate void LabelUpdatedDelegate(string labelId, string labelName);
        public delegate void LabelDeletedDelegate(string labelId);
        public delegate void OrderDetailsViewedDelegate(string cardId, int orderId);

        #endregion

        #region COM Events

        public event ControlReadyDelegate ControlReady;
        public event ErrorOccurredDelegate ErrorOccurred;
        public event NavigationCompletedDelegate NavigationCompleted;
        public event NavigationStartingDelegate NavigationStarting;
        public event CardSelectedDelegate CardSelected;
        public event CardDoubleClickDelegate CardDoubleClick;
        public event CardMovedDelegate CardMoved;
        public event CardAddedDelegate CardAdded;
        public event CardRemovedDelegate CardRemoved;
        public event CardUpdatedDelegate CardUpdated;
        public event BoardLoadedDelegate BoardLoaded;
        public event DataSavedDelegate DataSaved;
        public event DataLoadedDelegate DataLoaded;
        public event ColumnAddedDelegate ColumnAdded;
        public event ColumnRemovedDelegate ColumnRemoved;
        public event ColumnUpdatedDelegate ColumnUpdated;
        public event WipLimitExceededDelegate WipLimitExceeded;
        public event ColumnReorderedHandler ColumnReordered;
        public event BoardSwitchedDelegate BoardSwitched;
        public event BoardCreatedDelegate BoardCreated;
        public event BoardRenamedDelegate BoardRenamed;
        public event BoardDeletedDelegate BoardDeleted;
        public event BoardListChangedDelegate BoardListChanged;
        public event LabelCreatedDelegate LabelCreated;
        public event LabelUpdatedDelegate LabelUpdated;
        public event LabelDeletedDelegate LabelDeleted;
        public event OrderDetailsViewedDelegate OrderDetailsViewed;

        #endregion

        #region Constructor

        /// <summary>
        /// Constructor must be parameterless for COM.
        /// CRITICAL: DO NOT create child controls here - use OnHandleCreated.
        /// </summary>
        public WebKanBanCOMControl()
        {
            // Field initialization ONLY
            _isReady = false;
            _lastError = string.Empty;
            _currentSource = string.Empty;
            _isInitialized = false;

            _databasePath = string.Empty;
            _columnsJson = string.Empty;
            _cardsJson = string.Empty;
            _swimlanesJson = string.Empty;
            _swimlanesEnabled = false;
            _selectedCardId = 0;
            _nextCardId = 1;

            _cards = new List<KanbanCard>();
            _columns = new List<KanbanColumn>();
            _swimlanes = new List<KanbanSwimlane>();
            _boards = new List<KanbanBoard>();
            _labels = new List<KanbanLabel>();

            // Initialize with default columns
            _columns.Add(new KanbanColumn { id = "todo", title = "To Do", displayOrder = 0, wipLimit = 0, headerColor = "#ebecf0", headerTextColor = "#172b4d", isCollapsed = false, description = "" });
            _columns.Add(new KanbanColumn { id = "inprogress", title = "In Progress", displayOrder = 1, wipLimit = 0, headerColor = "#ebecf0", headerTextColor = "#172b4d", isCollapsed = false, description = "" });
            _columns.Add(new KanbanColumn { id = "done", title = "Done", displayOrder = 2, wipLimit = 0, headerColor = "#ebecf0", headerTextColor = "#172b4d", isCollapsed = false, description = "" });

            Size = new Size(800, 600);
            DoubleBuffered = true;
        }

        /// <summary>
        /// Override OnHandleCreated to create WebView2 control.
        /// This is the ONLY safe place for Controls.Add() in COM controls.
        /// </summary>
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);

            if (!DesignMode && !_isInitialized)
            {
                BackColor = Color.White;
                InitializeWebView2Async();
            }
        }

        #endregion

        #region WebView2 Initialization

        private async void InitializeWebView2Async()
        {
            try
            {
                if (_isInitialized)
                    return;

                _isInitialized = true;

                _webView = new WebView2
                {
                    Dock = DockStyle.Fill
                };

                var env = await CoreWebView2Environment.CreateAsync(null, null, null);
                await _webView.EnsureCoreWebView2Async(env);

                _webView.CoreWebView2.Settings.IsScriptEnabled = true;
                _webView.CoreWebView2.Settings.AreDefaultScriptDialogsEnabled = true;
                _webView.CoreWebView2.Settings.IsWebMessageEnabled = true;
                _webView.CoreWebView2.Settings.AreDevToolsEnabled = true;

                // Set up virtual host mapping for local content
                _webView.CoreWebView2.SetVirtualHostNameToFolderMapping(
                    "localapp.clarioncontrols",
                    System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "wwwroot"),
                    CoreWebView2HostResourceAccessKind.Allow);

                // Create and register host object for JS->C# calls
                _hostObject = new WebKanBanCOMHostObject(this);
                _webView.CoreWebView2.AddHostObjectToScript("bridge", _hostObject);

                // Wire up navigation events
                _webView.CoreWebView2.NavigationStarting += CoreWebView2_NavigationStarting;
                _webView.CoreWebView2.NavigationCompleted += CoreWebView2_NavigationCompleted;
                _webView.CoreWebView2.WebMessageReceived += CoreWebView2_WebMessageReceived;

                Controls.Add(_webView);

                _isReady = true;
                RaiseControlReady();

                // Navigate to the Kanban board page
                Navigate("https://localapp.clarioncontrols/controls/webkanbancom/index.html");
            }
            catch (Exception ex)
            {
                _lastError = $"WebView2 initialization failed: {ex.Message}";
                RaiseErrorOccurred(_lastError);
            }
        }

        #endregion

        #region WebView2 Event Handlers

        private void CoreWebView2_NavigationStarting(object sender, CoreWebView2NavigationStartingEventArgs e)
        {
            try
            {
                RaiseNavigationStarting(e.Uri ?? string.Empty);
            }
            catch { }
        }

        private void CoreWebView2_NavigationCompleted(object sender, CoreWebView2NavigationCompletedEventArgs e)
        {
            try
            {
                _currentSource = _webView.Source?.ToString() ?? string.Empty;
                RaiseNavigationCompleted(_currentSource, e.IsSuccess);

                if (!e.IsSuccess)
                {
                    _lastError = $"Navigation failed with status: {e.WebErrorStatus}";
                    RaiseErrorOccurred(_lastError);
                }
            }
            catch { }
        }

        private static void LogToFile(string msg)
        {
            try
            {
                string logPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "WebKanBanCOM_debug.log");
                System.IO.File.AppendAllText(logPath, $"{DateTime.Now:HH:mm:ss.fff} {msg}\r\n");
            }
            catch { }
        }

        private void CoreWebView2_WebMessageReceived(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            try
            {
                LogToFile("=== WebMessageReceived ===");

                // Try string first (JS sends JSON.stringify())
                string message = e.TryGetWebMessageAsString();

                // If null, message was posted as object - use WebMessageAsJson
                if (message == null)
                {
                    message = e.WebMessageAsJson;
                    LogToFile($"WebMessage as JSON object: {message?.Substring(0, Math.Min(200, message?.Length ?? 0))}...");
                }
                else
                {
                    LogToFile($"WebMessage as string: {message?.Substring(0, Math.Min(200, message?.Length ?? 0))}...");
                }

                HandleWebMessage(message);
            }
            catch (Exception ex)
            {
                LogToFile($"WebMessage error: {ex.Message}");
                SetError($"WebMessage error: {ex.Message}");
            }
        }

        #endregion

        #region Message Handling

        private class WebMessage
        {
            public string action { get; set; }
            public Dictionary<string, object> data { get; set; }
        }

        internal void HandleWebMessage(string message)
        {
            try
            {
                if (string.IsNullOrEmpty(message))
                    return;

                var msg = JsonConvert.DeserializeObject<WebMessage>(message);
                if (msg == null) return;

                LogToFile($"HandleWebMessage: action = '{msg.action}'");

                switch (msg.action ?? string.Empty)
                {
                    case "ControlReady":
                        LogToFile("HandleWebMessage: ControlReady - board loaded");
                        RaiseBoardLoaded();
                        break;

                    case "CardSelected":
                        HandleCardSelected(msg.data);
                        break;

                    case "CardDoubleClick":
                        HandleCardDoubleClick(msg.data);
                        break;

                    case "CardMoved":
                        HandleCardMoved(msg.data);
                        break;

                    case "CardAdded":
                        HandleCardAdded(msg.data);
                        break;

                    case "CardRemoved":
                        HandleCardRemoved(msg.data);
                        break;

                    case "CardUpdated":
                        HandleCardUpdated(msg.data);
                        break;

                    case "CardsMoved":
                        HandleCardsMoved(msg.data);
                        break;

                    case "BulkAssignSalesperson":
                        HandleBulkAssignSalesperson(msg.data);
                        break;

                    case "Error":
                        if (msg.data != null && msg.data.ContainsKey("error"))
                            SetError(msg.data["error"]?.ToString() ?? "Unknown error");
                        break;

                    case "ColumnAdded":
                        LogToFile("HandleWebMessage: ColumnAdded case matched!");
                        HandleColumnAdded(msg.data);
                        break;

                    case "ColumnRemoved":
                        HandleColumnRemoved(msg.data);
                        break;

                    case "ColumnUpdated":
                        HandleColumnUpdated(msg.data);
                        break;

                    case "ColumnCollapsed":
                        HandleColumnCollapsed(msg.data);
                        break;

                    case "ColumnReordered":
                        HandleColumnReordered(msg.data);
                        break;

                    case "RuleAdded":
                        HandleRuleAdded(msg.data);
                        break;

                    case "RuleUpdated":
                        HandleRuleUpdated(msg.data);
                        break;

                    case "RuleDeleted":
                        HandleRuleDeleted(msg.data);
                        break;

                    case "BoardSwitched":
                        HandleBoardSwitched(msg.data);
                        break;

                    case "CreateBoard":
                        HandleCreateBoard(msg.data);
                        break;

                    case "RenameBoard":
                        HandleRenameBoard(msg.data);
                        break;

                    case "UpdateBoardSettings":
                        HandleUpdateBoardSettings(msg.data);
                        break;

                    case "SaveBoardSalespeople":
                        HandleSaveBoardSalespeople(msg.data);
                        break;

                    case "DeleteBoard":
                        HandleDeleteBoard(msg.data);
                        break;

                    case "CreateLabel":
                        HandleCreateLabel(msg.data);
                        break;

                    case "UpdateLabel":
                        HandleUpdateLabel(msg.data);
                        break;

                    case "DeleteLabel":
                        HandleDeleteLabel(msg.data);
                        break;

                    case "CreatePriority":
                        HandleCreatePriority(msg.data);
                        break;

                    case "UpdatePriority":
                        HandleUpdatePriority(msg.data);
                        break;

                    case "DeletePriority":
                        HandleDeletePriority(msg.data);
                        break;

                    case "ReorderPriorities":
                        HandleReorderPriorities(msg.data);
                        break;

                    case "GetOrderDetails":
                        HandleGetOrderDetails(msg.data);
                        break;
                }
            }
            catch (Exception ex)
            {
                SetError($"Message parse error: {ex.Message}");
            }
        }

        internal void HandleHostObjectMessage(string message)
        {
            HandleWebMessage(message);
        }

        private void HandleCardSelected(Dictionary<string, object> data)
        {
            if (data == null) return;
            int cardId = Convert.ToInt32(data.ContainsKey("cardId") ? data["cardId"] : 0);
            string columnId = data.ContainsKey("columnId") ? data["columnId"]?.ToString() : "";
            _selectedCardId = cardId;
            RaiseCardSelected(cardId, columnId);
        }

        private void HandleCardDoubleClick(Dictionary<string, object> data)
        {
            if (data == null) return;
            int cardId = Convert.ToInt32(data.ContainsKey("cardId") ? data["cardId"] : 0);
            RaiseCardDoubleClick(cardId);
        }

        private void HandleCardMoved(Dictionary<string, object> data)
        {
            if (data == null) return;
            int cardId = Convert.ToInt32(data.ContainsKey("cardId") ? data["cardId"] : 0);
            string sourceColumnId = data.ContainsKey("sourceColumnId") ? data["sourceColumnId"]?.ToString() : "";
            string targetColumnId = data.ContainsKey("targetColumnId") ? data["targetColumnId"]?.ToString() : "";
            int newIndex = Convert.ToInt32(data.ContainsKey("newIndex") ? data["newIndex"] : 0);
            string swimlane = data.ContainsKey("swimlane") ? data["swimlane"]?.ToString() : "";
            int? salespersonId = null;
            if (data.ContainsKey("salespersonId") && data["salespersonId"] != null)
            {
                salespersonId = Convert.ToInt32(data["salespersonId"]);
            }

            // Update internal state
            var card = _cards.Find(c => c.id == cardId);
            if (card != null)
            {
                card.column = targetColumnId;
                card.order = newIndex;
                card.swimlane = swimlane;
                card.salespersonId = salespersonId;

                // Save to database
                if (_dataProvider != null)
                {
                    bool saved = _dataProvider.UpdateCardPosition(cardId, targetColumnId, newIndex, swimlane, salespersonId);
                    if (!saved)
                    {
                        SetError($"Failed to save card {cardId} position: {_dataProvider.LastError}");
                    }
                }
            }
            else
            {
                // Card not in C# state - try database update anyway since JS says it exists
                SetError($"Card {cardId} not found in C# state - attempting database save");
                if (_dataProvider != null)
                {
                    bool saved = _dataProvider.UpdateCardPosition(cardId, targetColumnId, newIndex, swimlane, salespersonId);
                    if (!saved)
                    {
                        SetError($"Database save also failed for card {cardId}: {_dataProvider.LastError}");
                    }
                }
            }

            RaiseCardMoved(cardId, sourceColumnId, targetColumnId, newIndex);

            // Check WIP limit for target column after move
            CheckWipLimit(targetColumnId);
        }

        private void HandleCardsMoved(Dictionary<string, object> data)
        {
            if (data == null || !data.ContainsKey("cards")) return;

            var cardsList = data["cards"] as Newtonsoft.Json.Linq.JArray;
            if (cardsList == null) return;

            foreach (var cardData in cardsList)
            {
                var cardDict = cardData.ToObject<Dictionary<string, object>>();
                if (cardDict == null) continue;

                int cardId = Convert.ToInt32(cardDict["cardId"]);
                string targetColumnId = cardDict["targetColumnId"]?.ToString() ?? "";
                int newIndex = Convert.ToInt32(cardDict["newIndex"]);
                string swimlane = cardDict.ContainsKey("swimlane") ? cardDict["swimlane"]?.ToString() : "";

                int? salespersonId = null;
                if (cardDict.ContainsKey("salespersonId") && cardDict["salespersonId"] != null)
                {
                    salespersonId = Convert.ToInt32(cardDict["salespersonId"]);
                }

                // Update internal state
                var card = _cards.Find(c => c.id == cardId);
                if (card != null)
                {
                    card.column = targetColumnId;
                    card.order = newIndex;
                    card.swimlane = swimlane;
                    card.salespersonId = salespersonId;
                }

                // Save to database
                if (_dataProvider != null)
                {
                    _dataProvider.UpdateCardPosition(cardId, targetColumnId, newIndex, swimlane, salespersonId);
                }
            }
        }

        private void HandleCardAdded(Dictionary<string, object> data)
        {
            if (data == null) return;
            int cardId = Convert.ToInt32(data.ContainsKey("cardId") ? data["cardId"] : 0);
            string columnId = data.ContainsKey("columnId") ? data["columnId"]?.ToString() : "";
            RaiseCardAdded(cardId, columnId);
        }

        private void HandleCardRemoved(Dictionary<string, object> data)
        {
            if (data == null) return;
            int cardId = Convert.ToInt32(data.ContainsKey("cardId") ? data["cardId"] : 0);
            _cards.RemoveAll(c => c.id == cardId);
            RaiseCardRemoved(cardId);
        }

        private void HandleCardUpdated(Dictionary<string, object> data)
        {
            if (data == null) return;
            int cardId = Convert.ToInt32(data.ContainsKey("cardId") ? data["cardId"] : 0);

            // Extract and save updated card data
            if (data.ContainsKey("card"))
            {
                try
                {
                    var cardObj = data["card"];
                    // Handle both JObject and Dictionary cases
                    var cardJson = JsonConvert.SerializeObject(cardObj);
                    var cardData = JsonConvert.DeserializeObject<Dictionary<string, object>>(cardJson);

                    if (cardData != null)
                    {
                        var card = _cards.Find(c => c.id == cardId);
                        if (card != null)
                        {
                            // Update fields from JS
                            if (cardData.ContainsKey("dueDate"))
                                card.dueDate = cardData["dueDate"]?.ToString() ?? "";
                            if (cardData.ContainsKey("priority"))
                                card.priority = cardData["priority"]?.ToString() ?? "normal";
                            if (cardData.ContainsKey("title"))
                                card.title = cardData["title"]?.ToString() ?? "";
                            if (cardData.ContainsKey("color"))
                                card.color = cardData["color"]?.ToString() ?? "#1976d2";
                            if (cardData.ContainsKey("description"))
                                card.description = cardData["description"]?.ToString() ?? "";

                            // Handle labelIds
                            if (cardData.ContainsKey("labelIds") && _dataProvider != null)
                            {
                                var labelIdsJson = JsonConvert.SerializeObject(cardData["labelIds"]);
                                var newLabelIds = JsonConvert.DeserializeObject<List<object>>(labelIdsJson) ?? new List<object>();

                                // Get current labels for this card
                                var currentLabelIds = card.labels?.Select(l => l.id).ToList() ?? new List<string>();

                                // Remove labels no longer assigned
                                foreach (var oldId in currentLabelIds)
                                {
                                    if (!newLabelIds.Any(n => n?.ToString() == oldId))
                                    {
                                        _dataProvider.RemoveLabelFromCard(cardId, oldId);
                                    }
                                }

                                // Add newly assigned labels
                                foreach (var newId in newLabelIds)
                                {
                                    string idStr = newId?.ToString();
                                    if (!string.IsNullOrEmpty(idStr) && !currentLabelIds.Contains(idStr))
                                    {
                                        _dataProvider.AddLabelToCard(cardId, idStr);
                                    }
                                }

                                // Update internal card.labels list
                                card.labels = _labels?.Where(l => newLabelIds.Any(n => n?.ToString() == l.id)).ToList()
                                              ?? new List<KanbanLabel>();
                            }

                            // Save to database
                            if (_dataProvider != null)
                            {
                                var cardsJson = JsonConvert.SerializeObject(_cards);
                                _dataProvider.SaveCards(cardsJson);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    LogToFile($"HandleCardUpdated error: {ex.Message}");
                }
            }

            RaiseCardUpdated(cardId);
        }

        private void HandleBulkAssignSalesperson(Dictionary<string, object> data)
        {
            if (data == null || _dataProvider == null) return;

            try
            {
                // Extract cardIds array
                List<int> cardIds = new List<int>();
                if (data.ContainsKey("cardIds") && data["cardIds"] != null)
                {
                    var idsArray = data["cardIds"] as Newtonsoft.Json.Linq.JArray;
                    if (idsArray != null)
                    {
                        foreach (var id in idsArray)
                        {
                            if (int.TryParse(id?.ToString(), out int cardId))
                            {
                                cardIds.Add(cardId);
                            }
                        }
                    }
                }

                // Extract salespersonId (can be null)
                int? salespersonId = null;
                if (data.ContainsKey("salespersonId") && data["salespersonId"] != null)
                {
                    if (int.TryParse(data["salespersonId"]?.ToString(), out int spId))
                    {
                        salespersonId = spId;
                    }
                }

                // Update each card
                foreach (var cardId in cardIds)
                {
                    // Update in database
                    _dataProvider.UpdateCardSalesperson(cardId, salespersonId);

                    // Update in-memory card
                    var card = _cards.Find(c => c.id == cardId);
                    if (card != null)
                    {
                        card.salespersonId = salespersonId;
                    }
                }

                LogToFile($"BulkAssignSalesperson: Updated {cardIds.Count} cards to salesperson {salespersonId?.ToString() ?? "null"}");
            }
            catch (Exception ex)
            {
                LogToFile($"HandleBulkAssignSalesperson error: {ex.Message}");
            }
        }

        private void HandleCreateLabel(Dictionary<string, object> data)
        {
            if (data == null) return;

            try
            {
                if (data.ContainsKey("label"))
                {
                    var labelJson = JsonConvert.SerializeObject(data["label"]);
                    var labelData = JsonConvert.DeserializeObject<Dictionary<string, object>>(labelJson);

                    if (labelData != null)
                    {
                        string id = labelData.ContainsKey("id") ? labelData["id"]?.ToString() : Guid.NewGuid().ToString();
                        string name = labelData.ContainsKey("name") ? labelData["name"]?.ToString() : "";
                        string colorHex = labelData.ContainsKey("colorHex") ? labelData["colorHex"]?.ToString() : "#808080";

                        if (_dataProvider != null && !string.IsNullOrEmpty(name))
                        {
                            _dataProvider.SaveLabel(id, name, colorHex, _currentBoardId);

                            // Add to internal list
                            if (_labels == null) _labels = new List<KanbanLabel>();
                            _labels.Add(new KanbanLabel { id = id, name = name, colorHex = colorHex });

                            LogToFile($"Label created: {id} - {name}");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                LogToFile($"HandleCreateLabel error: {ex.Message}");
            }
        }

        private void HandleUpdateLabel(Dictionary<string, object> data)
        {
            if (data == null) return;

            try
            {
                string labelId = data.ContainsKey("labelId") ? data["labelId"]?.ToString() : "";
                string name = data.ContainsKey("name") ? data["name"]?.ToString() : "";
                string colorHex = data.ContainsKey("colorHex") ? data["colorHex"]?.ToString() : "";

                if (_dataProvider != null && !string.IsNullOrEmpty(labelId))
                {
                    var label = _labels?.Find(l => l.id == labelId);
                    if (label != null)
                    {
                        if (!string.IsNullOrEmpty(name)) label.name = name;
                        if (!string.IsNullOrEmpty(colorHex)) label.colorHex = colorHex;

                        _dataProvider.SaveLabel(label.id, label.name, label.colorHex, _currentBoardId);
                        LogToFile($"Label updated: {labelId}");
                    }
                }
            }
            catch (Exception ex)
            {
                LogToFile($"HandleUpdateLabel error: {ex.Message}");
            }
        }

        private void HandleDeleteLabel(Dictionary<string, object> data)
        {
            if (data == null) return;

            try
            {
                string labelId = data.ContainsKey("labelId") ? data["labelId"]?.ToString() : "";

                if (_dataProvider != null && !string.IsNullOrEmpty(labelId))
                {
                    _dataProvider.DeleteLabel(labelId);
                    _labels?.RemoveAll(l => l.id == labelId);
                    LogToFile($"Label deleted: {labelId}");
                }
            }
            catch (Exception ex)
            {
                LogToFile($"HandleDeleteLabel error: {ex.Message}");
            }
        }

        private void HandleCreatePriority(Dictionary<string, object> data)
        {
            if (data == null) return;

            try
            {
                if (data.ContainsKey("priority"))
                {
                    var priorityJson = JsonConvert.SerializeObject(data["priority"]);
                    var priorityData = JsonConvert.DeserializeObject<Dictionary<string, object>>(priorityJson);

                    if (priorityData != null)
                    {
                        string id = priorityData.ContainsKey("id") ? priorityData["id"]?.ToString() : Guid.NewGuid().ToString();
                        string name = priorityData.ContainsKey("name") ? priorityData["name"]?.ToString() : "";
                        string color = priorityData.ContainsKey("color") ? priorityData["color"]?.ToString() : "#1976d2";
                        string bgColor = priorityData.ContainsKey("bgColor") ? priorityData["bgColor"]?.ToString() : "";
                        int order = priorityData.ContainsKey("order") ? Convert.ToInt32(priorityData["order"]) : _priorities?.Count + 1 ?? 1;

                        if (_dataProvider != null && !string.IsNullOrEmpty(name))
                        {
                            _dataProvider.SavePriority(id, name, color, bgColor, order, _currentBoardId);

                            // Add to internal list
                            if (_priorities == null) _priorities = new List<KanbanPriority>();
                            _priorities.Add(new KanbanPriority { id = id, name = name, color = color, bgColor = bgColor, order = order });

                            LogToFile($"Priority created: {id} - {name}");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                LogToFile($"HandleCreatePriority error: {ex.Message}");
            }
        }

        private void HandleUpdatePriority(Dictionary<string, object> data)
        {
            if (data == null) return;

            try
            {
                string priorityId = data.ContainsKey("priorityId") ? data["priorityId"]?.ToString() : "";
                string name = data.ContainsKey("name") ? data["name"]?.ToString() : "";
                string color = data.ContainsKey("color") ? data["color"]?.ToString() : "";
                int order = data.ContainsKey("order") ? Convert.ToInt32(data["order"]) : 0;

                if (_dataProvider != null && !string.IsNullOrEmpty(priorityId))
                {
                    var priority = _priorities?.Find(p => p.id == priorityId);
                    if (priority != null)
                    {
                        if (!string.IsNullOrEmpty(name)) priority.name = name;
                        if (!string.IsNullOrEmpty(color))
                        {
                            priority.color = color;
                            priority.bgColor = LightenColor(color, 0.9);
                        }
                        if (order > 0) priority.order = order;

                        _dataProvider.SavePriority(priority.id, priority.name, priority.color, priority.bgColor, priority.order, _currentBoardId);
                        LogToFile($"Priority updated: {priorityId}");
                    }
                }
            }
            catch (Exception ex)
            {
                LogToFile($"HandleUpdatePriority error: {ex.Message}");
            }
        }

        private void HandleDeletePriority(Dictionary<string, object> data)
        {
            if (data == null) return;

            try
            {
                string priorityId = data.ContainsKey("priorityId") ? data["priorityId"]?.ToString() : "";

                if (_dataProvider != null && !string.IsNullOrEmpty(priorityId))
                {
                    _dataProvider.DeletePriority(priorityId);
                    _priorities?.RemoveAll(p => p.id == priorityId);
                    LogToFile($"Priority deleted: {priorityId}");
                }
            }
            catch (Exception ex)
            {
                LogToFile($"HandleDeletePriority error: {ex.Message}");
            }
        }

        private void HandleReorderPriorities(Dictionary<string, object> data)
        {
            if (data == null) return;

            try
            {
                if (data.ContainsKey("priorities"))
                {
                    var prioritiesJson = JsonConvert.SerializeObject(data["priorities"]);
                    var priorityOrders = JsonConvert.DeserializeObject<List<Dictionary<string, object>>>(prioritiesJson);

                    if (priorityOrders != null && _dataProvider != null)
                    {
                        var orderUpdates = new List<KeyValuePair<string, int>>();

                        foreach (var item in priorityOrders)
                        {
                            string id = item.ContainsKey("id") ? item["id"]?.ToString() : "";
                            int order = item.ContainsKey("order") ? Convert.ToInt32(item["order"]) : 0;

                            if (!string.IsNullOrEmpty(id))
                            {
                                orderUpdates.Add(new KeyValuePair<string, int>(id, order));

                                // Update internal list
                                var priority = _priorities?.Find(p => p.id == id);
                                if (priority != null) priority.order = order;
                            }
                        }

                        _dataProvider.UpdatePriorityOrders(orderUpdates);
                        LogToFile($"Priorities reordered: {orderUpdates.Count} items");
                    }
                }
            }
            catch (Exception ex)
            {
                LogToFile($"HandleReorderPriorities error: {ex.Message}");
            }
        }

        private void HandleGetOrderDetails(Dictionary<string, object> data)
        {
            if (data == null) return;

            try
            {
                string cardId = data.ContainsKey("cardId") ? data["cardId"]?.ToString() : "";

                if (string.IsNullOrEmpty(cardId))
                {
                    LogToFile("HandleGetOrderDetails: cardId is empty");
                    return;
                }

                LogToFile($"HandleGetOrderDetails: Getting order details for cardId={cardId}");

                // Get order details from database
                string orderDetailsJson = GetOrderDetailsJson(cardId);

                // Send response to JavaScript
                var response = new
                {
                    action = "OrderDetailsLoaded",
                    data = new
                    {
                        cardId = cardId,
                        orderDetails = JsonConvert.DeserializeObject<object>(orderDetailsJson)
                    }
                };

                string responseJson = JsonConvert.SerializeObject(response);
                ExecuteScript($"window.handleOrderDetailsResponse && window.handleOrderDetailsResponse({responseJson});");

                // Fire event if order exists
                var orderData = JsonConvert.DeserializeObject<Dictionary<string, object>>(orderDetailsJson);
                if (orderData != null && orderData.ContainsKey("hasOrder") && Convert.ToBoolean(orderData["hasOrder"]))
                {
                    // Extract orderId from the order object if it exists
                    int orderId = 0;
                    if (orderData.ContainsKey("order"))
                    {
                        var orderObj = JsonConvert.DeserializeObject<Dictionary<string, object>>(
                            JsonConvert.SerializeObject(orderData["order"]));
                        if (orderObj != null && orderObj.ContainsKey("orderId"))
                        {
                            orderId = Convert.ToInt32(orderObj["orderId"]);
                        }
                    }
                    RaiseOrderDetailsViewed(cardId, orderId);
                }

                LogToFile($"HandleGetOrderDetails: Response sent for cardId={cardId}");
            }
            catch (Exception ex)
            {
                LogToFile($"HandleGetOrderDetails error: {ex.Message}");
                SetError($"HandleGetOrderDetails error: {ex.Message}");
            }
        }

        private string LightenColor(string hexColor, double factor)
        {
            try
            {
                string hex = hexColor.TrimStart('#');
                int r = Convert.ToInt32(hex.Substring(0, 2), 16);
                int g = Convert.ToInt32(hex.Substring(2, 2), 16);
                int b = Convert.ToInt32(hex.Substring(4, 2), 16);

                r = (int)(r * (1 - factor) + 255 * factor);
                g = (int)(g * (1 - factor) + 255 * factor);
                b = (int)(b * (1 - factor) + 255 * factor);

                return $"#{r:X2}{g:X2}{b:X2}";
            }
            catch
            {
                return "#f5f5f5";
            }
        }

        private void HandleColumnAdded(Dictionary<string, object> data)
        {
            LogToFile("=== HandleColumnAdded START ===");

            if (data == null)
            {
                LogToFile("HandleColumnAdded: data is NULL");
                return;
            }

            string columnId = data.ContainsKey("columnId") ? data["columnId"]?.ToString() : "";
            LogToFile($"HandleColumnAdded: columnId = {columnId}");

            // Parse column data if provided
            if (data.ContainsKey("column"))
            {
                LogToFile("HandleColumnAdded: 'column' key found in data");
                try
                {
                    var columnJson = JsonConvert.SerializeObject(data["column"]);
                    LogToFile($"HandleColumnAdded: columnJson = {columnJson}");

                    var newColumn = JsonConvert.DeserializeObject<KanbanColumn>(columnJson);
                    LogToFile($"HandleColumnAdded: deserialized title = {newColumn?.title ?? "NULL"}");

                    if (newColumn != null && !_columns.Exists(c => c.id == newColumn.id))
                    {
                        _columns.Add(newColumn);
                        LogToFile($"HandleColumnAdded: Added to _columns list");

                        // Save the new column to the database immediately
                        if (_dataProvider != null)
                        {
                            LogToFile("HandleColumnAdded: Calling SaveColumn...");
                            bool saved = _dataProvider.SaveColumn(
                                newColumn.id,
                                newColumn.title,
                                newColumn.displayOrder,
                                newColumn.wipLimit,
                                newColumn.headerColor ?? "",
                                newColumn.headerTextColor ?? "",
                                newColumn.isCollapsed,
                                newColumn.description ?? "",
                                _currentBoardId);

                            LogToFile($"HandleColumnAdded: SaveColumn returned {saved}");
                            if (!saved)
                            {
                                LogToFile($"ERROR: Failed to save column '{newColumn.title}': {_dataProvider.LastError}");
                            }
                        }
                        else
                        {
                            LogToFile("WARNING: _dataProvider is NULL");
                        }
                    }
                    else
                    {
                        LogToFile($"HandleColumnAdded: Column not added - newColumn={newColumn != null}, exists={_columns.Exists(c => c.id == newColumn?.id)}");
                    }
                }
                catch (Exception ex)
                {
                    LogToFile($"ERROR in HandleColumnAdded: {ex.Message}");
                }
            }
            else
            {
                LogToFile("HandleColumnAdded: 'column' key NOT found in data");
            }

            LogToFile("=== HandleColumnAdded END ===");
            RaiseColumnAdded(columnId);
        }

        private void HandleColumnRemoved(Dictionary<string, object> data)
        {
            if (data == null) return;
            string columnId = data.ContainsKey("columnId") ? data["columnId"]?.ToString() : "";
            _columns.RemoveAll(c => c.id == columnId);

            // Delete the column from the database
            if (_dataProvider != null && !string.IsNullOrEmpty(columnId))
            {
                _dataProvider.DeleteColumn(columnId);
            }

            RaiseColumnRemoved(columnId);
        }

        private void HandleColumnUpdated(Dictionary<string, object> data)
        {
            if (data == null) return;
            string columnId = data.ContainsKey("columnId") ? data["columnId"]?.ToString() : "";

            // Update column settings if provided
            if (data.ContainsKey("settings"))
            {
                try
                {
                    var settingsJson = JsonConvert.SerializeObject(data["settings"]);
                    var settings = JsonConvert.DeserializeObject<Dictionary<string, object>>(settingsJson);
                    var column = _columns.Find(c => c.id == columnId);

                    if (column != null && settings != null)
                    {
                        if (settings.ContainsKey("title")) column.title = settings["title"]?.ToString();
                        if (settings.ContainsKey("wipLimit")) column.wipLimit = Convert.ToInt32(settings["wipLimit"]);
                        if (settings.ContainsKey("headerColor")) column.headerColor = settings["headerColor"]?.ToString();
                        if (settings.ContainsKey("headerTextColor")) column.headerTextColor = settings["headerTextColor"]?.ToString();
                        if (settings.ContainsKey("description")) column.description = settings["description"]?.ToString();

                        // Save updated column to the database
                        if (_dataProvider != null)
                        {
                            bool saved = _dataProvider.SaveColumn(
                                column.id,
                                column.title,
                                column.displayOrder,
                                column.wipLimit,
                                column.headerColor ?? "",
                                column.headerTextColor ?? "",
                                column.isCollapsed,
                                column.description ?? "",
                                _currentBoardId);

                            if (!saved)
                            {
                                System.Diagnostics.Trace.WriteLine($"ERROR: Failed to update column '{column.title}': {_dataProvider.LastError}");
                            }
                        }
                        else
                        {
                            System.Diagnostics.Trace.WriteLine($"WARNING: Column '{column.title}' updated but no database loaded");
                        }

                        // Check WIP limit after update
                        CheckWipLimit(columnId);
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Trace.WriteLine($"ERROR in HandleColumnUpdated: {ex.Message}");
                }
            }

            RaiseColumnUpdated(columnId);
        }

        private void HandleColumnCollapsed(Dictionary<string, object> data)
        {
            if (data == null) return;
            string columnId = data.ContainsKey("columnId") ? data["columnId"]?.ToString() : "";
            bool isCollapsed = data.ContainsKey("isCollapsed") && Convert.ToBoolean(data["isCollapsed"]);

            var column = _columns.Find(c => c.id == columnId);
            if (column != null)
            {
                column.isCollapsed = isCollapsed;

                // Save collapsed state to the database
                if (_dataProvider != null)
                {
                    _dataProvider.SaveColumn(
                        column.id,
                        column.title,
                        column.displayOrder,
                        column.wipLimit,
                        column.headerColor ?? "",
                        column.headerTextColor ?? "",
                        column.isCollapsed,
                        column.description ?? "",
                        _currentBoardId);
                }
            }

            RaiseColumnUpdated(columnId);
        }

        private void HandleColumnReordered(Dictionary<string, object> data)
        {
            if (data == null || !data.ContainsKey("columnIds")) return;

            var columnIdsJson = data["columnIds"]?.ToString();
            if (string.IsNullOrEmpty(columnIdsJson)) return;

            var columnIds = JsonConvert.DeserializeObject<List<string>>(columnIdsJson);
            if (columnIds == null) return;

            // Update internal column order
            for (int i = 0; i < columnIds.Count; i++)
            {
                var column = _columns.Find(c => c.id == columnIds[i]);
                if (column != null) column.displayOrder = i;
            }
            _columns.Sort((a, b) => a.displayOrder.CompareTo(b.displayOrder));

            // Save all columns with updated displayOrder to the database
            if (_dataProvider != null)
            {
                foreach (var column in _columns)
                {
                    _dataProvider.SaveColumn(
                        column.id,
                        column.title,
                        column.displayOrder,
                        column.wipLimit,
                        column.headerColor ?? "",
                        column.headerTextColor ?? "",
                        column.isCollapsed,
                        column.description ?? "",
                        _currentBoardId);
                }
            }

            // Fire event to Clarion
            ColumnReordered?.Invoke(JsonConvert.SerializeObject(columnIds));
        }

        private void HandleRuleAdded(Dictionary<string, object> data)
        {
            if (data == null) return;
            string columnId = data.ContainsKey("columnId") ? data["columnId"]?.ToString() : "";

            if (data.ContainsKey("rule"))
            {
                var ruleObj = data["rule"];
                var ruleJson = JsonConvert.SerializeObject(ruleObj);
                var rule = JsonConvert.DeserializeObject<Dictionary<string, object>>(ruleJson);

                if (rule != null)
                {
                    string ruleName = rule.ContainsKey("ruleName") ? rule["ruleName"]?.ToString() : "";
                    string triggerType = rule.ContainsKey("triggerType") ? rule["triggerType"]?.ToString() : "";
                    string actionType = rule.ContainsKey("actionType") ? rule["actionType"]?.ToString() : "";
                    // actionConfig is already a JSON string from JS - don't re-serialize it
                    string actionConfig = rule.ContainsKey("actionConfig") ? rule["actionConfig"]?.ToString() : "{}";
                    bool isEnabled = rule.ContainsKey("isEnabled") && Convert.ToBoolean(rule["isEnabled"]);
                    int displayOrder = rule.ContainsKey("displayOrder") ? Convert.ToInt32(rule["displayOrder"]) : 0;

                    if (_dataProvider != null)
                    {
                        int ruleId = _dataProvider.SaveAutomationRule(columnId, ruleName, triggerType, actionType, actionConfig, isEnabled, displayOrder);
                        if (ruleId <= 0)
                        {
                            SetError($"Failed to save automation rule: {_dataProvider.LastError}");
                        }
                    }
                }
            }
        }

        private void HandleRuleUpdated(Dictionary<string, object> data)
        {
            if (data == null) return;
            string columnId = data.ContainsKey("columnId") ? data["columnId"]?.ToString() : "";

            if (data.ContainsKey("rule"))
            {
                var ruleObj = data["rule"];
                var ruleJson = JsonConvert.SerializeObject(ruleObj);
                var rule = JsonConvert.DeserializeObject<Dictionary<string, object>>(ruleJson);

                if (rule != null)
                {
                    int ruleId = rule.ContainsKey("id") ? Convert.ToInt32(rule["id"]) : 0;
                    string ruleName = rule.ContainsKey("ruleName") ? rule["ruleName"]?.ToString() : "";
                    string triggerType = rule.ContainsKey("triggerType") ? rule["triggerType"]?.ToString() : "";
                    string actionType = rule.ContainsKey("actionType") ? rule["actionType"]?.ToString() : "";
                    // actionConfig is already a JSON string from JS - don't re-serialize it
                    string actionConfig = rule.ContainsKey("actionConfig") ? rule["actionConfig"]?.ToString() : "{}";
                    bool isEnabled = rule.ContainsKey("isEnabled") && Convert.ToBoolean(rule["isEnabled"]);
                    int displayOrder = rule.ContainsKey("displayOrder") ? Convert.ToInt32(rule["displayOrder"]) : 0;

                    if (_dataProvider != null && ruleId > 0)
                    {
                        bool saved = _dataProvider.UpdateAutomationRule(ruleId, columnId, ruleName, triggerType, actionType, actionConfig, isEnabled, displayOrder);
                        if (!saved)
                        {
                            SetError($"Failed to update automation rule: {_dataProvider.LastError}");
                        }
                    }
                }
            }
        }

        private void HandleRuleDeleted(Dictionary<string, object> data)
        {
            if (data == null) return;
            int ruleId = data.ContainsKey("ruleId") ? Convert.ToInt32(data["ruleId"]) : 0;

            if (_dataProvider != null && ruleId > 0)
            {
                int deleted = _dataProvider.DeleteAutomationRule(ruleId);
                if (deleted <= 0)
                {
                    SetError($"Failed to delete automation rule: {_dataProvider.LastError}");
                }
            }
        }

        private void HandleBoardSwitched(Dictionary<string, object> data)
        {
            if (data == null) return;
            string boardId = data.ContainsKey("boardId") ? data["boardId"]?.ToString() : "";
            if (!string.IsNullOrEmpty(boardId))
            {
                LoadBoardById(boardId);
            }
        }

        private void HandleCreateBoard(Dictionary<string, object> data)
        {
            if (data == null) return;
            string name = data.ContainsKey("name") ? data["name"]?.ToString() : "New Board";
            string backgroundColor = data.ContainsKey("backgroundColor") ? data["backgroundColor"]?.ToString() : "#ffffff";

            string newBoardId = CreateBoard(name, backgroundColor);
            if (!string.IsNullOrEmpty(newBoardId))
            {
                LoadBoardById(newBoardId);
                NotifyBoardListChanged();
            }
        }

        private void HandleRenameBoard(Dictionary<string, object> data)
        {
            if (data == null) return;
            string boardId = data.ContainsKey("boardId") ? data["boardId"]?.ToString() : "";
            string newName = data.ContainsKey("newName") ? data["newName"]?.ToString() : "";

            if (!string.IsNullOrEmpty(boardId) && !string.IsNullOrEmpty(newName))
            {
                RenameBoard(boardId, newName);
                NotifyBoardListChanged();
            }
        }

        private void HandleUpdateBoardSettings(Dictionary<string, object> data)
        {
            if (data == null) return;
            string boardId = data.ContainsKey("boardId") ? data["boardId"]?.ToString() : "";
            string name = data.ContainsKey("name") ? data["name"]?.ToString() : "";
            string backgroundColor = data.ContainsKey("backgroundColor") ? data["backgroundColor"]?.ToString() : "#ffffff";
            bool swimlanesEnabled = data.ContainsKey("swimlanesEnabled") && Convert.ToBoolean(data["swimlanesEnabled"]);

            if (!string.IsNullOrEmpty(boardId))
            {
                UpdateBoardSettings(boardId, name, backgroundColor, swimlanesEnabled);
                NotifyBoardListChanged();
            }
        }

        private void HandleSaveBoardSalespeople(Dictionary<string, object> data)
        {
            if (data == null) return;
            string boardId = data.ContainsKey("boardId") ? data["boardId"]?.ToString() : "";

            if (!string.IsNullOrEmpty(boardId))
            {
                var salespersonIds = new List<int>();
                if (data.ContainsKey("salespersonIds") && data["salespersonIds"] != null)
                {
                    var idsArray = data["salespersonIds"] as Newtonsoft.Json.Linq.JArray;
                    if (idsArray != null)
                    {
                        foreach (var id in idsArray)
                        {
                            if (int.TryParse(id.ToString(), out int spId))
                            {
                                salespersonIds.Add(spId);
                            }
                        }
                    }
                }

                _dataProvider.SaveBoardSalespeople(boardId, salespersonIds);

                // Reload board salespeople
                string boardSalespeopleJson = _dataProvider.LoadSalespeopleForBoard(boardId);
                _boardSalespeople = JsonConvert.DeserializeObject<List<Salesperson>>(boardSalespeopleJson) ?? new List<Salesperson>();
            }
        }

        private void HandleDeleteBoard(Dictionary<string, object> data)
        {
            if (data == null) return;
            string boardId = data.ContainsKey("boardId") ? data["boardId"]?.ToString() : "";

            if (!string.IsNullOrEmpty(boardId))
            {
                DeleteBoard(boardId);
                NotifyBoardListChanged();
            }
        }

        /// <summary>
        /// Notifies JavaScript that the board list has changed and updates the UI.
        /// </summary>
        private void NotifyBoardListChanged()
        {
            try
            {
                string boardsJson = JsonConvert.SerializeObject(_boards);
                string currentId = _currentBoardId ?? "";
                string currentName = _currentBoardName ?? "";
                // Escape quotes for JavaScript string
                currentName = currentName.Replace("'", "\\'");
                ExecuteScript($"window.updateBoardList({boardsJson}, '{currentId}', '{currentName}');");
            }
            catch (Exception ex)
            {
                SetError($"NotifyBoardListChanged error: {ex.Message}");
            }
        }

        internal string GetBoardDataJson()
        {
            var boardData = new
            {
                columns = _columns,
                cards = _cards,
                swimlanes = _swimlanes,
                swimlanesEnabled = _swimlanesEnabled,
                currentBoardId = _currentBoardId,
                currentBoardName = _currentBoardName,
                boards = _boards,
                labels = _labels,
                priorities = _priorities,
                allSalespeople = _allSalespeople,
                boardSalespeople = _boardSalespeople
            };
            return JsonConvert.SerializeObject(boardData);
        }

        #endregion

        #region IWebKanBanCOMControl Properties

        [ComVisible(true)]
        [Description("Gets whether WebView2 is ready")]
        public bool IsReady
        {
            get { return _isReady; }
        }

        [ComVisible(true)]
        [Description("Gets the last error message")]
        public string LastError
        {
            get { return _lastError ?? string.Empty; }
        }

        [ComVisible(true)]
        [Description("Gets the current source URL")]
        public string Source
        {
            get { return _currentSource ?? string.Empty; }
        }

        [ComVisible(true)]
        [Description("Gets or sets the database path for SQLite")]
        public string DatabasePath
        {
            get { return _databasePath ?? string.Empty; }
            set { _databasePath = value ?? string.Empty; }
        }

        [ComVisible(true)]
        [Description("Gets or sets the columns JSON data")]
        public string ColumnsJson
        {
            get
            {
                return JsonConvert.SerializeObject(_columns);
            }
            set
            {
                try
                {
                    if (!string.IsNullOrEmpty(value))
                    {
                        _columns = JsonConvert.DeserializeObject<List<KanbanColumn>>(value) ?? new List<KanbanColumn>();
                    }
                }
                catch (Exception ex)
                {
                    SetError($"Invalid columns JSON: {ex.Message}");
                }
            }
        }

        [ComVisible(true)]
        [Description("Gets or sets the cards JSON data")]
        public string CardsJson
        {
            get
            {
                return JsonConvert.SerializeObject(_cards);
            }
            set
            {
                try
                {
                    if (!string.IsNullOrEmpty(value))
                    {
                        _cards = JsonConvert.DeserializeObject<List<KanbanCard>>(value) ?? new List<KanbanCard>();
                        // Update next card ID
                        foreach (var card in _cards)
                        {
                            if (card.id >= _nextCardId)
                                _nextCardId = card.id + 1;
                        }
                    }
                }
                catch (Exception ex)
                {
                    SetError($"Invalid cards JSON: {ex.Message}");
                }
            }
        }

        [ComVisible(true)]
        [Description("Gets or sets the swimlanes JSON data")]
        public string SwimlanesJson
        {
            get
            {
                return JsonConvert.SerializeObject(_swimlanes);
            }
            set
            {
                try
                {
                    if (!string.IsNullOrEmpty(value))
                    {
                        _swimlanes = JsonConvert.DeserializeObject<List<KanbanSwimlane>>(value) ?? new List<KanbanSwimlane>();
                    }
                }
                catch (Exception ex)
                {
                    SetError($"Invalid swimlanes JSON: {ex.Message}");
                }
            }
        }

        [ComVisible(true)]
        [Description("Gets or sets whether swimlanes are enabled")]
        public bool SwimlanesEnabled
        {
            get { return _swimlanesEnabled; }
            set { _swimlanesEnabled = value; }
        }

        [ComVisible(true)]
        [Description("Gets the currently selected card ID")]
        public int SelectedCardId
        {
            get { return _selectedCardId; }
        }

        [ComVisible(true)]
        [Description("Gets the current board ID")]
        public string CurrentBoardId
        {
            get { return _currentBoardId ?? ""; }
        }

        [ComVisible(true)]
        [Description("Gets the current board name")]
        public string CurrentBoardName
        {
            get { return _currentBoardName ?? ""; }
        }

        [ComVisible(true)]
        [Description("Gets all boards as JSON")]
        public string BoardsJson
        {
            get { return JsonConvert.SerializeObject(_boards ?? new List<KanbanBoard>()); }
        }

        [ComVisible(true)]
        [Description("Gets the number of boards")]
        public int BoardCount
        {
            get { return _boards?.Count ?? 0; }
        }

        #endregion

        #region IWebKanBanCOMControl Methods

        [ComVisible(true)]
        [Description("Navigate to a URL")]
        public void Navigate(string url)
        {
            try
            {
                if (!_isReady || _webView == null)
                {
                    SetError("WebView2 not ready");
                    return;
                }

                if (string.IsNullOrEmpty(url))
                {
                    SetError("URL cannot be empty");
                    return;
                }

                _webView.CoreWebView2.Navigate(url);
            }
            catch (Exception ex)
            {
                SetError($"Navigate error: {ex.Message}");
            }
        }

        [ComVisible(true)]
        [Description("Refresh the current page")]
        public new void Refresh()
        {
            try
            {
                if (!_isReady || _webView == null)
                {
                    SetError("WebView2 not ready");
                    return;
                }

                _webView.CoreWebView2.Reload();
            }
            catch (Exception ex)
            {
                SetError($"Refresh error: {ex.Message}");
            }
        }

        [ComVisible(true)]
        [Description("Execute JavaScript code")]
        public async void ExecuteScript(string script)
        {
            try
            {
                if (!_isReady || _webView == null)
                {
                    SetError("WebView2 not ready");
                    return;
                }

                if (string.IsNullOrEmpty(script))
                {
                    SetError("Script cannot be empty");
                    return;
                }

                await _webView.CoreWebView2.ExecuteScriptAsync(script);
            }
            catch (Exception ex)
            {
                SetError($"ExecuteScript error: {ex.Message}");
            }
        }

        [ComVisible(true)]
        [Description("Post a message to JavaScript")]
        public void PostMessage(string message)
        {
            try
            {
                if (!_isReady || _webView == null)
                {
                    SetError("WebView2 not ready");
                    return;
                }

                if (string.IsNullOrEmpty(message))
                {
                    SetError("Message cannot be empty");
                    return;
                }

                _webView.CoreWebView2.PostWebMessageAsString(message);
            }
            catch (Exception ex)
            {
                SetError($"PostMessage error: {ex.Message}");
            }
        }

        [ComVisible(true)]
        [Description("Shows control name and version information")]
        public void About()
        {
            try
            {
                var assembly = System.Reflection.Assembly.GetExecutingAssembly();
                var name = assembly.GetName().Name;
                var version = assembly.GetName().Version;
                var versionStr = $"{version.Major}.{version.Minor}.{version.Build}";

                MessageBox.Show(
                    $"{name}\nVersion: {versionStr}\nWebView2 Runtime: {CoreWebView2Environment.GetAvailableBrowserVersionString()}\n\nA feature-rich Kanban board control with drag-and-drop, priorities, colors, due dates, swimlanes, and SQLite persistence.",
                    "About",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch { }
        }

        [ComVisible(true)]
        [Description("Loads the Kanban board with current data")]
        public void LoadBoard()
        {
            try
            {
                if (!_isReady || _webView == null)
                {
                    SetError("WebView2 not ready");
                    return;
                }

                var boardData = GetBoardDataJson();
                var script = $"window.loadKanbanBoard({boardData});";
                ExecuteScript(script);
            }
            catch (Exception ex)
            {
                SetError($"LoadBoard error: {ex.Message}");
            }
        }

        [ComVisible(true)]
        [Description("Adds a new card to the specified column")]
        public int AddCard(string title, string columnId, string priority, string color)
        {
            try
            {
                var newCard = new KanbanCard
                {
                    id = _nextCardId++,
                    title = title ?? "New Card",
                    column = columnId ?? "todo",
                    priority = priority ?? "normal",
                    color = color ?? "#1976d2",
                    dueDate = "",
                    swimlane = "",
                    order = _cards.FindAll(c => c.column == columnId).Count,
                    description = ""
                };

                _cards.Add(newCard);

                // Update UI
                var cardJson = JsonConvert.SerializeObject(newCard);
                ExecuteScript($"window.addCard({cardJson});");

                RaiseCardAdded(newCard.id, newCard.column);
                return newCard.id;
            }
            catch (Exception ex)
            {
                SetError($"AddCard error: {ex.Message}");
                return 0;
            }
        }

        [ComVisible(true)]
        [Description("Removes a card by ID")]
        public void RemoveCard(int cardId)
        {
            try
            {
                _cards.RemoveAll(c => c.id == cardId);
                ExecuteScript($"window.removeCard({cardId});");
                RaiseCardRemoved(cardId);
            }
            catch (Exception ex)
            {
                SetError($"RemoveCard error: {ex.Message}");
            }
        }

        [ComVisible(true)]
        [Description("Updates a card's properties")]
        public void UpdateCard(int cardId, string title, string priority, string color, string dueDate)
        {
            try
            {
                var card = _cards.Find(c => c.id == cardId);
                if (card == null)
                {
                    SetError($"Card {cardId} not found");
                    return;
                }

                if (!string.IsNullOrEmpty(title)) card.title = title;
                if (!string.IsNullOrEmpty(priority)) card.priority = priority;
                if (!string.IsNullOrEmpty(color)) card.color = color;
                if (dueDate != null) card.dueDate = dueDate;

                var cardJson = JsonConvert.SerializeObject(card);
                ExecuteScript($"window.updateCard({cardJson});");
                RaiseCardUpdated(cardId);
            }
            catch (Exception ex)
            {
                SetError($"UpdateCard error: {ex.Message}");
            }
        }

        [ComVisible(true)]
        [Description("Moves a card to a different column")]
        public void MoveCard(int cardId, string targetColumnId, int targetIndex)
        {
            try
            {
                var card = _cards.Find(c => c.id == cardId);
                if (card == null)
                {
                    SetError($"Card {cardId} not found");
                    return;
                }

                string sourceColumnId = card.column;
                card.column = targetColumnId;
                card.order = targetIndex;

                ExecuteScript($"window.moveCard({cardId}, '{targetColumnId}', {targetIndex});");
                RaiseCardMoved(cardId, sourceColumnId, targetColumnId, targetIndex);
            }
            catch (Exception ex)
            {
                SetError($"MoveCard error: {ex.Message}");
            }
        }

        [ComVisible(true)]
        [Description("Loads cards from SQLite database")]
        public void LoadCardsFromDatabase(string tableName)
        {
            try
            {
                if (_dataProvider == null)
                {
                    SetError("Database connection not configured");
                    return;
                }

                string json = _dataProvider.ExecuteQueryToJson($"SELECT * FROM [{tableName}]");
                var loadedCards = JsonConvert.DeserializeObject<List<KanbanCard>>(json);

                if (loadedCards != null)
                {
                    _cards = loadedCards;
                    foreach (var card in _cards)
                    {
                        if (card.id >= _nextCardId)
                            _nextCardId = card.id + 1;
                    }

                    LoadBoard();
                    RaiseDataLoaded(true, _cards.Count);
                }
                else
                {
                    RaiseDataLoaded(false, 0);
                }
            }
            catch (Exception ex)
            {
                SetError($"LoadCardsFromDatabase error: {ex.Message}");
                RaiseDataLoaded(false, 0);
            }
        }

        [ComVisible(true)]
        [Description("Saves cards to SQLite database")]
        public void SaveCardsToDatabase(string tableName)
        {
            try
            {
                if (_dataProvider == null)
                {
                    SetError("Database connection not configured");
                    RaiseDataSaved(false);
                    return;
                }

                // Ensure the table exists
                if (!_dataProvider.EnsureKanbanTableExists())
                {
                    SetError($"Failed to ensure table exists: {_dataProvider.LastError}");
                    RaiseDataSaved(false);
                    return;
                }

                // Serialize cards and save
                var json = JsonConvert.SerializeObject(_cards);
                if (_dataProvider.SaveCards(json))
                {
                    RaiseDataSaved(true);
                }
                else
                {
                    SetError($"SaveCardsToDatabase error: {_dataProvider.LastError}");
                    RaiseDataSaved(false);
                }
            }
            catch (Exception ex)
            {
                SetError($"SaveCardsToDatabase error: {ex.Message}");
                RaiseDataSaved(false);
            }
        }

        [ComVisible(true)]
        [Description("Gets card data as JSON")]
        public string GetCardJson(int cardId)
        {
            try
            {
                var card = _cards.Find(c => c.id == cardId);
                return card != null ? JsonConvert.SerializeObject(card) : "{}";
            }
            catch (Exception ex)
            {
                SetError($"GetCardJson error: {ex.Message}");
                return "{}";
            }
        }

        [ComVisible(true)]
        [Description("Filters cards by priority")]
        public void FilterByPriority(string priority)
        {
            try
            {
                ExecuteScript($"window.filterByPriority('{priority ?? "all"}');");
            }
            catch (Exception ex)
            {
                SetError($"FilterByPriority error: {ex.Message}");
            }
        }

        [ComVisible(true)]
        [Description("Clears all filters")]
        public void ClearFilters()
        {
            try
            {
                ExecuteScript("window.clearFilters();");
            }
            catch (Exception ex)
            {
                SetError($"ClearFilters error: {ex.Message}");
            }
        }

        [ComVisible(true)]
        [Description("Searches cards by title, description, and label names")]
        public void Search(string query)
        {
            try
            {
                var message = new
                {
                    action = "Search",
                    data = new { query = query ?? "" }
                };
                PostMessage(JsonConvert.SerializeObject(message));
            }
            catch (Exception ex)
            {
                SetError($"Search error: {ex.Message}");
            }
        }

        [ComVisible(true)]
        [Description("Clears the current search")]
        public void ClearSearch()
        {
            try
            {
                var message = new
                {
                    action = "ClearSearch",
                    data = new { }
                };
                PostMessage(JsonConvert.SerializeObject(message));
            }
            catch (Exception ex)
            {
                SetError($"ClearSearch error: {ex.Message}");
            }
        }

        [ComVisible(true)]
        [Description("Sets a card's swimlane")]
        public void SetCardSwimlane(int cardId, string swimlaneId)
        {
            try
            {
                var card = _cards.Find(c => c.id == cardId);
                if (card == null)
                {
                    SetError($"Card {cardId} not found");
                    return;
                }

                card.swimlane = swimlaneId ?? "";
                ExecuteScript($"window.setCardSwimlane({cardId}, '{swimlaneId ?? ""}');");
                RaiseCardUpdated(cardId);
            }
            catch (Exception ex)
            {
                SetError($"SetCardSwimlane error: {ex.Message}");
            }
        }

        [ComVisible(true)]
        [Description("Sets database connection")]
        public void SetDatabaseConnection(string databasePath, string password)
        {
            try
            {
                _databasePath = databasePath ?? "";
                _dataProvider = new SqliteDataProvider();
                _dataProvider.SetConnection(databasePath, "", "", password ?? "");
            }
            catch (Exception ex)
            {
                SetError($"SetDatabaseConnection error: {ex.Message}");
            }
        }

        [ComVisible(true)]
        [Description("Tests database connection")]
        public bool TestDatabaseConnection()
        {
            try
            {
                if (_dataProvider == null)
                {
                    SetError("Database connection not configured");
                    return false;
                }

                return _dataProvider.TestConnection();
            }
            catch (Exception ex)
            {
                SetError($"TestDatabaseConnection error: {ex.Message}");
                return false;
            }
        }

        [ComVisible(true)]
        [Description("Loads Kanban board from SQLite database, creating if needed")]
        public bool LoadDatabase(string filename)
        {
            try
            {
                if (string.IsNullOrEmpty(filename))
                {
                    SetError("Database filename cannot be empty");
                    return false;
                }

                // Store the database path
                _databasePath = filename;

                // Create data provider and set connection
                _dataProvider = new SqliteDataProvider();
                _dataProvider.SetConnection(filename, "", "", "");

                // Ensure tables exist (creates database file if needed)
                if (!_dataProvider.EnsureKanbanTableExists())
                {
                    SetError($"Failed to create cards table: {_dataProvider.LastError}");
                    return false;
                }

                // Ensure column tables exist
                if (!_dataProvider.EnsureColumnTablesExist())
                {
                    SetError($"Failed to create column tables: {_dataProvider.LastError}");
                    return false;
                }

                // Ensure boards table exists and migrate schema
                if (!_dataProvider.EnsureBoardsTableExists())
                {
                    SetError($"Failed to create boards table: {_dataProvider.LastError}");
                    return false;
                }

                // Ensure board-salespeople junction table exists
                if (!_dataProvider.EnsureBoardSalespeopleTableExists())
                {
                    SetError($"Failed to create board salespeople table: {_dataProvider.LastError}");
                    return false;
                }

                // Migrate existing data to board schema
                if (!_dataProvider.MigrateToBoardSchema())
                {
                    SetError($"Failed to migrate to board schema: {_dataProvider.LastError}");
                    return false;
                }

                // Ensure label tables exist
                if (!_dataProvider.EnsureLabelTablesExist())
                {
                    SetError($"Failed to create label tables: {_dataProvider.LastError}");
                    return false;
                }

                // Ensure priority table exists
                if (!_dataProvider.EnsurePriorityTableExists())
                {
                    SetError($"Failed to create priority table: {_dataProvider.LastError}");
                    return false;
                }

                // Load all boards
                string boardsJson = _dataProvider.LoadBoards();
                var loadedBoards = JsonConvert.DeserializeObject<List<KanbanBoard>>(boardsJson);

                if (loadedBoards != null && loadedBoards.Count > 0)
                {
                    _boards = loadedBoards;
                }
                else
                {
                    _boards = new List<KanbanBoard>();
                }

                // Determine which board to load
                string defaultBoardId = null;

                if (_boards.Count > 0)
                {
                    // Try to find the default board
                    var defaultBoard = _boards.Find(b => b.isDefault);
                    if (defaultBoard != null)
                    {
                        defaultBoardId = defaultBoard.id;
                    }
                    else
                    {
                        // Use the first board
                        defaultBoardId = _boards[0].id;
                    }
                }
                else
                {
                    // No boards exist - create a default board
                    defaultBoardId = Guid.NewGuid().ToString();
                    var defaultBoard = new KanbanBoard
                    {
                        id = defaultBoardId,
                        name = "My Board",
                        backgroundColorHex = "#ffffff",
                        isDefault = true,
                        displayOrder = 0
                    };

                    if (_dataProvider.SaveBoard(defaultBoardId, "My Board", "#ffffff", true, 0))
                    {
                        _boards.Add(defaultBoard);
                    }
                    else
                    {
                        SetError($"Failed to create default board: {_dataProvider.LastError}");
                        return false;
                    }
                }

                // Load the default board
                LoadBoardById(defaultBoardId);

                RaiseDataLoaded(true, _cards.Count);
                return true;
            }
            catch (Exception ex)
            {
                SetError($"LoadDatabase error: {ex.Message}");
                RaiseDataLoaded(false, 0);
                return false;
            }
        }

        [ComVisible(true)]
        [Description("Saves all cards and columns to the currently loaded database")]
        public bool SaveDatabase()
        {
            try
            {
                if (_dataProvider == null)
                {
                    SetError("No database loaded. Call LoadDatabase first.");
                    return false;
                }

                // Serialize cards to JSON
                string cardsJson = JsonConvert.SerializeObject(_cards);

                // Save cards to database
                if (!_dataProvider.SaveCards(cardsJson))
                {
                    SetError($"SaveDatabase error (cards): {_dataProvider.LastError}");
                    RaiseDataSaved(false);
                    return false;
                }

                // Save columns to database
                foreach (var column in _columns)
                {
                    if (!_dataProvider.SaveColumn(
                        column.id,
                        column.title,
                        column.displayOrder,
                        column.wipLimit,
                        column.headerColor ?? "#ebecf0",
                        column.headerTextColor ?? "#172b4d",
                        column.isCollapsed,
                        column.description ?? "",
                        _currentBoardId))
                    {
                        SetError($"SaveDatabase error (columns): {_dataProvider.LastError}");
                        RaiseDataSaved(false);
                        return false;
                    }
                }

                RaiseDataSaved(true);
                return true;
            }
            catch (Exception ex)
            {
                SetError($"SaveDatabase error: {ex.Message}");
                RaiseDataSaved(false);
                return false;
            }
        }

        [ComVisible(true)]
        [Description("Adds a new column to the board")]
        public void AddColumn(string id, string title, int insertIndex)
        {
            try
            {
                var newColumn = new KanbanColumn
                {
                    id = id ?? Guid.NewGuid().ToString(),
                    title = title ?? "New Column",
                    displayOrder = insertIndex >= 0 ? insertIndex : _columns.Count,
                    wipLimit = 0,
                    headerColor = "#ebecf0",
                    headerTextColor = "#172b4d",
                    isCollapsed = false,
                    description = ""
                };

                if (insertIndex >= 0 && insertIndex < _columns.Count)
                {
                    _columns.Insert(insertIndex, newColumn);
                    // Update display order for all columns after insertion
                    for (int i = insertIndex; i < _columns.Count; i++)
                    {
                        _columns[i].displayOrder = i;
                    }
                }
                else
                {
                    _columns.Add(newColumn);
                }

                // Update UI
                var columnJson = JsonConvert.SerializeObject(newColumn);
                ExecuteScript($"window.addColumn({columnJson}, {insertIndex});");

                RaiseColumnAdded(newColumn.id);
            }
            catch (Exception ex)
            {
                SetError($"AddColumn error: {ex.Message}");
            }
        }

        [ComVisible(true)]
        [Description("Updates column settings from JSON")]
        public void UpdateColumn(string columnId, string settingsJson)
        {
            try
            {
                var column = _columns.Find(c => c.id == columnId);
                if (column == null)
                {
                    SetError($"Column {columnId} not found");
                    return;
                }

                var settings = JsonConvert.DeserializeObject<Dictionary<string, object>>(settingsJson);
                if (settings == null) return;

                if (settings.ContainsKey("title")) column.title = settings["title"]?.ToString();
                if (settings.ContainsKey("wipLimit")) column.wipLimit = Convert.ToInt32(settings["wipLimit"]);
                if (settings.ContainsKey("headerColor")) column.headerColor = settings["headerColor"]?.ToString();
                if (settings.ContainsKey("headerTextColor")) column.headerTextColor = settings["headerTextColor"]?.ToString();
                if (settings.ContainsKey("isCollapsed")) column.isCollapsed = Convert.ToBoolean(settings["isCollapsed"]);
                if (settings.ContainsKey("description")) column.description = settings["description"]?.ToString();

                // Save to database
                if (_dataProvider != null)
                {
                    _dataProvider.SaveColumn(
                        column.id,
                        column.title,
                        column.displayOrder,
                        column.wipLimit,
                        column.headerColor ?? "",
                        column.headerTextColor ?? "",
                        column.isCollapsed,
                        column.description ?? "",
                        _currentBoardId);
                }

                var columnJson = JsonConvert.SerializeObject(column);
                ExecuteScript($"window.updateColumn({columnJson});");

                RaiseColumnUpdated(columnId);
            }
            catch (Exception ex)
            {
                SetError($"UpdateColumn error: {ex.Message}");
            }
        }

        [ComVisible(true)]
        [Description("Removes a column (fails if cards exist in column)")]
        public bool RemoveColumn(string columnId)
        {
            try
            {
                int cardCount = _cards.FindAll(c => c.column == columnId).Count;
                if (cardCount > 0)
                {
                    SetError($"Cannot remove column '{columnId}': {cardCount} cards still exist. Move or delete cards first.");
                    return false;
                }

                int removed = _columns.RemoveAll(c => c.id == columnId);
                if (removed == 0)
                {
                    SetError($"Column {columnId} not found");
                    return false;
                }

                // Update display order for remaining columns
                for (int i = 0; i < _columns.Count; i++)
                {
                    _columns[i].displayOrder = i;
                }

                ExecuteScript($"window.removeColumn('{columnId}');");
                RaiseColumnRemoved(columnId);
                return true;
            }
            catch (Exception ex)
            {
                SetError($"RemoveColumn error: {ex.Message}");
                return false;
            }
        }

        [ComVisible(true)]
        [Description("Gets column data as JSON")]
        public string GetColumnJson(string columnId)
        {
            try
            {
                var column = _columns.Find(c => c.id == columnId);
                return column != null ? JsonConvert.SerializeObject(column) : "{}";
            }
            catch (Exception ex)
            {
                SetError($"GetColumnJson error: {ex.Message}");
                return "{}";
            }
        }

        [ComVisible(true)]
        [Description("Reorders columns based on JSON array of column IDs")]
        public void ReorderColumns(string columnIdsJson)
        {
            try
            {
                var columnIds = JsonConvert.DeserializeObject<List<string>>(columnIdsJson);
                if (columnIds == null) return;

                var reorderedColumns = new List<KanbanColumn>();
                for (int i = 0; i < columnIds.Count; i++)
                {
                    var column = _columns.Find(c => c.id == columnIds[i]);
                    if (column != null)
                    {
                        column.displayOrder = i;
                        reorderedColumns.Add(column);
                    }
                }

                _columns = reorderedColumns;
                ExecuteScript($"window.reorderColumns({columnIdsJson});");
            }
            catch (Exception ex)
            {
                SetError($"ReorderColumns error: {ex.Message}");
            }
        }

        [ComVisible(true)]
        [Description("Sets the WIP limit for a column")]
        public void SetColumnWipLimit(string columnId, int limit)
        {
            try
            {
                var column = _columns.Find(c => c.id == columnId);
                if (column == null)
                {
                    SetError($"Column {columnId} not found");
                    return;
                }

                column.wipLimit = limit;
                ExecuteScript($"window.setColumnWipLimit('{columnId}', {limit});");
                RaiseColumnUpdated(columnId);

                // Check if WIP limit is now exceeded
                CheckWipLimit(columnId);
            }
            catch (Exception ex)
            {
                SetError($"SetColumnWipLimit error: {ex.Message}");
            }
        }

        [ComVisible(true)]
        [Description("Toggles a column's collapsed state")]
        public void ToggleColumnCollapse(string columnId)
        {
            try
            {
                var column = _columns.Find(c => c.id == columnId);
                if (column == null)
                {
                    SetError($"Column {columnId} not found");
                    return;
                }

                column.isCollapsed = !column.isCollapsed;
                ExecuteScript($"window.toggleColumnCollapse('{columnId}');");
                RaiseColumnUpdated(columnId);
            }
            catch (Exception ex)
            {
                SetError($"ToggleColumnCollapse error: {ex.Message}");
            }
        }

        private void CheckWipLimit(string columnId)
        {
            var column = _columns.Find(c => c.id == columnId);
            if (column != null && column.wipLimit > 0)
            {
                int cardCount = _cards.FindAll(c => c.column == columnId).Count;
                if (cardCount > column.wipLimit)
                {
                    RaiseWipLimitExceeded(columnId, cardCount, column.wipLimit);
                }
            }
        }

        [ComVisible(true)]
        [Description("Switches to a different board")]
        public bool SwitchBoard(string boardId)
        {
            try
            {
                if (string.IsNullOrEmpty(boardId))
                {
                    SetError("Board ID cannot be empty");
                    return false;
                }

                LoadBoardById(boardId);
                return true;
            }
            catch (Exception ex)
            {
                SetError($"SwitchBoard error: {ex.Message}");
                return false;
            }
        }

        [ComVisible(true)]
        [Description("Creates a new board")]
        public string CreateBoard(string name, string backgroundColor)
        {
            try
            {
                if (_dataProvider == null)
                {
                    SetError("No database loaded");
                    return "";
                }

                string newBoardId = Guid.NewGuid().ToString();
                string boardName = string.IsNullOrEmpty(name) ? "New Board" : name;
                string bgColor = string.IsNullOrEmpty(backgroundColor) ? "#ffffff" : backgroundColor;
                int displayOrder = _boards?.Count ?? 0;

                // Save board to database
                if (!_dataProvider.SaveBoard(newBoardId, boardName, bgColor, false, displayOrder))
                {
                    SetError($"Failed to create board: {_dataProvider.LastError}");
                    return "";
                }

                // Add to boards list
                var newBoard = new KanbanBoard
                {
                    id = newBoardId,
                    name = boardName,
                    backgroundColorHex = bgColor,
                    isDefault = false,
                    displayOrder = displayOrder
                };

                if (_boards == null)
                    _boards = new List<KanbanBoard>();

                _boards.Add(newBoard);

                // Create default columns for the new board
                CreateDefaultColumns(newBoardId);

                // Raise events
                RaiseBoardCreated(newBoardId, boardName);
                RaiseBoardListChanged(_boards.Count);

                return newBoardId;
            }
            catch (Exception ex)
            {
                SetError($"CreateBoard error: {ex.Message}");
                return "";
            }
        }

        [ComVisible(true)]
        [Description("Renames a board")]
        public bool RenameBoard(string boardId, string newName)
        {
            try
            {
                if (_dataProvider == null)
                {
                    SetError("No database loaded");
                    return false;
                }

                if (string.IsNullOrEmpty(boardId) || string.IsNullOrEmpty(newName))
                {
                    SetError("Board ID and new name cannot be empty");
                    return false;
                }

                var board = _boards?.Find(b => b.id == boardId);
                if (board == null)
                {
                    SetError($"Board {boardId} not found");
                    return false;
                }

                string oldName = board.name;
                board.name = newName;

                // Save to database
                if (!_dataProvider.SaveBoard(board.id, board.name, board.backgroundColorHex, board.isDefault, board.displayOrder))
                {
                    SetError($"Failed to rename board: {_dataProvider.LastError}");
                    board.name = oldName; // Revert
                    return false;
                }

                // Update current board name if this is the active board
                if (boardId == _currentBoardId)
                {
                    _currentBoardName = newName;

                    // Notify JavaScript to update UI
                    ExecuteScript($"if (window.updateCurrentBoardName) {{ window.updateCurrentBoardName('{newName.Replace("'", "\\'")}'); }}");
                }

                RaiseBoardRenamed(boardId, oldName, newName);
                return true;
            }
            catch (Exception ex)
            {
                SetError($"RenameBoard error: {ex.Message}");
                return false;
            }
        }

        [ComVisible(true)]
        [Description("Updates board settings including name, background color, and swimlanes enabled")]
        public bool UpdateBoardSettings(string boardId, string name, string backgroundColor, bool swimlanesEnabled)
        {
            try
            {
                if (_dataProvider == null)
                {
                    SetError("No database loaded");
                    return false;
                }

                if (string.IsNullOrEmpty(boardId))
                {
                    SetError("Board ID cannot be empty");
                    return false;
                }

                var board = _boards?.Find(b => b.id == boardId);
                if (board == null)
                {
                    SetError("Board not found");
                    return false;
                }

                // Get current display order and isDefault
                int displayOrder = board.displayOrder;
                bool isDefault = board.isDefault;

                // Save to database
                _dataProvider.SaveBoard(boardId, name, backgroundColor, isDefault, displayOrder, swimlanesEnabled);

                // Update local state
                board.name = name;
                board.backgroundColorHex = backgroundColor;
                board.swimlanesEnabled = swimlanesEnabled;

                if (boardId == _currentBoardId)
                {
                    _currentBoardName = name;
                    _swimlanesEnabled = swimlanesEnabled;
                }

                return true;
            }
            catch (Exception ex)
            {
                SetError($"UpdateBoardSettings error: {ex.Message}");
                return false;
            }
        }

        [ComVisible(true)]
        [Description("Deletes a board")]
        public bool DeleteBoard(string boardId)
        {
            try
            {
                if (_dataProvider == null)
                {
                    SetError("No database loaded");
                    return false;
                }

                if (string.IsNullOrEmpty(boardId))
                {
                    SetError("Board ID cannot be empty");
                    return false;
                }

                // Check if it's the last board
                if (_boards == null || _boards.Count <= 1)
                {
                    SetError("Cannot delete the last board");
                    return false;
                }

                // Delete from database
                if (_dataProvider.DeleteBoard(boardId) <= 0)
                {
                    SetError($"Failed to delete board: {_dataProvider.LastError}");
                    return false;
                }

                // Remove from list
                _boards.RemoveAll(b => b.id == boardId);

                // If the current board was deleted, switch to another board
                if (boardId == _currentBoardId)
                {
                    if (_boards.Count > 0)
                    {
                        LoadBoardById(_boards[0].id);
                    }
                }

                RaiseBoardDeleted(boardId);
                RaiseBoardListChanged(_boards.Count);
                return true;
            }
            catch (Exception ex)
            {
                SetError($"DeleteBoard error: {ex.Message}");
                return false;
            }
        }

        [ComVisible(true)]
        [Description("Gets a board's data as JSON")]
        public string GetBoardJson(string boardId)
        {
            try
            {
                if (_dataProvider == null)
                {
                    SetError("No database loaded");
                    return "{}";
                }

                if (string.IsNullOrEmpty(boardId))
                {
                    SetError("Board ID cannot be empty");
                    return "{}";
                }

                string boardJson = _dataProvider.LoadBoard(boardId);
                return boardJson ?? "{}";
            }
            catch (Exception ex)
            {
                SetError($"GetBoardJson error: {ex.Message}");
                return "{}";
            }
        }

        [ComVisible(true)]
        [Description("Duplicates a board")]
        public string DuplicateBoard(string sourceBoardId, string newName, bool includeCards)
        {
            try
            {
                if (_dataProvider == null)
                {
                    SetError("No database loaded");
                    return "";
                }

                if (string.IsNullOrEmpty(sourceBoardId))
                {
                    SetError("Source board ID cannot be empty");
                    return "";
                }

                // Create new board
                string newBoardId = CreateBoard(newName, "#ffffff");
                if (string.IsNullOrEmpty(newBoardId))
                {
                    return "";
                }

                // Load source board columns
                string sourceColumnsJson = _dataProvider.LoadColumnsForBoard(sourceBoardId);
                var sourceColumns = JsonConvert.DeserializeObject<List<KanbanColumn>>(sourceColumnsJson);

                if (sourceColumns != null)
                {
                    // Copy columns
                    foreach (var col in sourceColumns)
                    {
                        _dataProvider.SaveColumn(col.id, col.title, col.displayOrder, col.wipLimit,
                            col.headerColor, col.headerTextColor, col.isCollapsed, col.description, newBoardId);
                    }

                    if (includeCards)
                    {
                        // Load and copy cards
                        string sourceCardsJson = _dataProvider.LoadCardsForBoard(sourceBoardId);
                        var sourceCards = JsonConvert.DeserializeObject<List<KanbanCard>>(sourceCardsJson);

                        if (sourceCards != null)
                        {
                            foreach (var card in sourceCards)
                            {
                                // Generate new card ID
                                card.id = _nextCardId++;

                                // Save card to new board (need to add this method to data provider)
                                // For now, we'll skip card duplication as it requires additional database methods
                            }
                        }
                    }
                }

                return newBoardId;
            }
            catch (Exception ex)
            {
                SetError($"DuplicateBoard error: {ex.Message}");
                return "";
            }
        }

        [ComVisible(true)]
        [Description("Reorders boards")]
        public void ReorderBoards(string boardIdsJson)
        {
            try
            {
                if (_dataProvider == null)
                {
                    SetError("No database loaded");
                    return;
                }

                if (string.IsNullOrEmpty(boardIdsJson))
                {
                    SetError("Board IDs JSON cannot be empty");
                    return;
                }

                var boardIds = JsonConvert.DeserializeObject<List<string>>(boardIdsJson);
                if (boardIds == null)
                {
                    SetError("Invalid board IDs JSON");
                    return;
                }

                // Update display order for each board
                for (int i = 0; i < boardIds.Count; i++)
                {
                    var board = _boards?.Find(b => b.id == boardIds[i]);
                    if (board != null)
                    {
                        board.displayOrder = i;
                        _dataProvider.SaveBoard(board.id, board.name, board.backgroundColorHex, board.isDefault, board.displayOrder);
                    }
                }

                // Sort boards by display order
                if (_boards != null)
                {
                    _boards.Sort((a, b) => a.displayOrder.CompareTo(b.displayOrder));
                }

                RaiseBoardListChanged(_boards?.Count ?? 0);
            }
            catch (Exception ex)
            {
                SetError($"ReorderBoards error: {ex.Message}");
            }
        }

        #endregion

        #region Label Management Methods

        [ComVisible(true)]
        [Description("Creates a new label")]
        public string CreateLabel(string name, string colorHex)
        {
            try
            {
                if (_dataProvider == null)
                {
                    SetError("No database loaded");
                    return "";
                }

                if (string.IsNullOrEmpty(name))
                {
                    SetError("Label name cannot be empty");
                    return "";
                }

                string labelId = Guid.NewGuid().ToString();
                string color = string.IsNullOrEmpty(colorHex) ? "#808080" : colorHex;

                // Save label to database
                if (!_dataProvider.SaveLabel(labelId, name, color, _currentBoardId))
                {
                    SetError($"Failed to create label: {_dataProvider.LastError}");
                    return "";
                }

                // Add to labels list
                var newLabel = new KanbanLabel
                {
                    id = labelId,
                    name = name,
                    colorHex = color
                };

                if (_labels == null)
                    _labels = new List<KanbanLabel>();

                _labels.Add(newLabel);

                // Raise event
                RaiseLabelCreated(labelId, name);

                return labelId;
            }
            catch (Exception ex)
            {
                SetError($"CreateLabel error: {ex.Message}");
                return "";
            }
        }

        [ComVisible(true)]
        [Description("Updates an existing label")]
        public bool UpdateLabel(string labelId, string name, string colorHex)
        {
            try
            {
                if (_dataProvider == null)
                {
                    SetError("No database loaded");
                    return false;
                }

                if (string.IsNullOrEmpty(labelId))
                {
                    SetError("Label ID cannot be empty");
                    return false;
                }

                var label = _labels?.Find(l => l.id == labelId);
                if (label == null)
                {
                    SetError($"Label {labelId} not found");
                    return false;
                }

                // Update label properties
                if (!string.IsNullOrEmpty(name))
                    label.name = name;
                if (!string.IsNullOrEmpty(colorHex))
                    label.colorHex = colorHex;

                // Save to database
                if (!_dataProvider.SaveLabel(label.id, label.name, label.colorHex, _currentBoardId))
                {
                    SetError($"Failed to update label: {_dataProvider.LastError}");
                    return false;
                }

                // Update all cards that have this label
                foreach (var card in _cards)
                {
                    var cardLabel = card.labels?.Find(l => l.id == labelId);
                    if (cardLabel != null)
                    {
                        cardLabel.name = label.name;
                        cardLabel.colorHex = label.colorHex;
                    }
                }

                // Notify JavaScript to update UI
                var labelJson = JsonConvert.SerializeObject(label);
                ExecuteScript($"if (window.updateLabel) {{ window.updateLabel({labelJson}); }}");

                RaiseLabelUpdated(labelId, label.name);
                return true;
            }
            catch (Exception ex)
            {
                SetError($"UpdateLabel error: {ex.Message}");
                return false;
            }
        }

        [ComVisible(true)]
        [Description("Deletes a label")]
        public bool DeleteLabel(string labelId)
        {
            try
            {
                if (_dataProvider == null)
                {
                    SetError("No database loaded");
                    return false;
                }

                if (string.IsNullOrEmpty(labelId))
                {
                    SetError("Label ID cannot be empty");
                    return false;
                }

                // Delete from database
                if (_dataProvider.DeleteLabel(labelId) <= 0)
                {
                    SetError($"Failed to delete label: {_dataProvider.LastError}");
                    return false;
                }

                // Remove from list
                _labels?.RemoveAll(l => l.id == labelId);

                // Remove from all cards
                foreach (var card in _cards)
                {
                    card.labels?.RemoveAll(l => l.id == labelId);
                }

                // Notify JavaScript to update UI
                ExecuteScript($"if (window.removeLabel) {{ window.removeLabel('{labelId}'); }}");

                RaiseLabelDeleted(labelId);
                return true;
            }
            catch (Exception ex)
            {
                SetError($"DeleteLabel error: {ex.Message}");
                return false;
            }
        }

        [ComVisible(true)]
        [Description("Adds a label to a card")]
        public bool AddLabelToCard(int cardId, string labelId)
        {
            try
            {
                if (_dataProvider == null)
                {
                    SetError("No database loaded");
                    return false;
                }

                var card = _cards.Find(c => c.id == cardId);
                if (card == null)
                {
                    SetError($"Card {cardId} not found");
                    return false;
                }

                var label = _labels?.Find(l => l.id == labelId);
                if (label == null)
                {
                    SetError($"Label {labelId} not found");
                    return false;
                }

                // Initialize labels list if needed
                if (card.labels == null)
                    card.labels = new List<KanbanLabel>();

                // Check if label already exists on card
                if (card.labels.Exists(l => l.id == labelId))
                {
                    return true; // Already exists, no error
                }

                // Add to database
                if (!_dataProvider.AddLabelToCard(cardId, labelId))
                {
                    SetError($"Failed to add label to card: {_dataProvider.LastError}");
                    return false;
                }

                // Add to card's labels list
                card.labels.Add(new KanbanLabel
                {
                    id = label.id,
                    name = label.name,
                    colorHex = label.colorHex
                });

                // Notify JavaScript to update UI
                var cardJson = JsonConvert.SerializeObject(card);
                ExecuteScript($"if (window.updateCard) {{ window.updateCard({cardJson}); }}");

                RaiseCardUpdated(cardId);
                return true;
            }
            catch (Exception ex)
            {
                SetError($"AddLabelToCard error: {ex.Message}");
                return false;
            }
        }

        [ComVisible(true)]
        [Description("Removes a label from a card")]
        public bool RemoveLabelFromCard(int cardId, string labelId)
        {
            try
            {
                if (_dataProvider == null)
                {
                    SetError("No database loaded");
                    return false;
                }

                var card = _cards.Find(c => c.id == cardId);
                if (card == null)
                {
                    SetError($"Card {cardId} not found");
                    return false;
                }

                // Remove from database
                if (!_dataProvider.RemoveLabelFromCard(cardId, labelId))
                {
                    SetError($"Failed to remove label from card: {_dataProvider.LastError}");
                    return false;
                }

                // Remove from card's labels list
                card.labels?.RemoveAll(l => l.id == labelId);

                // Notify JavaScript to update UI
                var cardJson = JsonConvert.SerializeObject(card);
                ExecuteScript($"if (window.updateCard) {{ window.updateCard({cardJson}); }}");

                RaiseCardUpdated(cardId);
                return true;
            }
            catch (Exception ex)
            {
                SetError($"RemoveLabelFromCard error: {ex.Message}");
                return false;
            }
        }

        [ComVisible(true)]
        [Description("Gets all labels as JSON")]
        public string GetLabelsJson()
        {
            try
            {
                return JsonConvert.SerializeObject(_labels ?? new List<KanbanLabel>());
            }
            catch (Exception ex)
            {
                SetError($"GetLabelsJson error: {ex.Message}");
                return "[]";
            }
        }

        #endregion

        #region Order Details Methods

        /// <summary>
        /// Gets complete order details for a card as JSON.
        /// Returns JSON with hasOrder boolean and full order data if exists.
        /// </summary>
        /// <param name="cardId">The card ID to get order details for</param>
        /// <returns>JSON string with order details or { "hasOrder": false } if no order exists</returns>
        [ComVisible(true)]
        [Description("Gets complete order details for a card as JSON")]
        public string GetOrderDetailsJson(string cardId)
        {
            try
            {
                if (_dataProvider == null)
                {
                    SetError("No database loaded");
                    return JsonConvert.SerializeObject(new { hasOrder = false });
                }

                if (string.IsNullOrEmpty(cardId))
                {
                    SetError("Card ID cannot be empty");
                    return JsonConvert.SerializeObject(new { hasOrder = false });
                }

                return _dataProvider.GetOrderDetails(cardId);
            }
            catch (Exception ex)
            {
                SetError($"GetOrderDetailsJson error: {ex.Message}");
                return JsonConvert.SerializeObject(new { hasOrder = false });
            }
        }

        /// <summary>
        /// Checks if an order exists for the given card ID.
        /// </summary>
        /// <param name="cardId">The card ID to check</param>
        /// <returns>True if an order exists for the card, false otherwise</returns>
        [ComVisible(true)]
        [Description("Checks if an order exists for a card")]
        public bool HasOrder(string cardId)
        {
            try
            {
                if (_dataProvider == null)
                {
                    SetError("No database loaded");
                    return false;
                }

                if (string.IsNullOrEmpty(cardId))
                {
                    SetError("Card ID cannot be empty");
                    return false;
                }

                return _dataProvider.CardHasOrder(cardId);
            }
            catch (Exception ex)
            {
                SetError($"HasOrder error: {ex.Message}");
                return false;
            }
        }

        #endregion

        #region Helper Methods

        private void LoadBoardById(string boardId)
        {
            try
            {
                _currentBoardId = boardId;
                var board = _boards?.Find(b => b.id == boardId);
                _currentBoardName = board?.name ?? "Untitled Board";

                // Load columns for this board
                string columnsJson = _dataProvider.LoadColumnsForBoard(boardId);
                var loadedColumns = JsonConvert.DeserializeObject<List<KanbanColumn>>(columnsJson);
                _columns = loadedColumns ?? new List<KanbanColumn>();

                // Create default columns if none exist
                if (_columns.Count == 0)
                {
                    CreateDefaultColumns(boardId);
                }

                // Load cards for this board
                string cardsJson = _dataProvider.LoadCardsForBoard(boardId);
                var loadedCards = JsonConvert.DeserializeObject<List<KanbanCard>>(cardsJson);
                _cards = loadedCards ?? new List<KanbanCard>();

                // Load labels for this board
                string labelsJson = _dataProvider.LoadLabels(boardId);
                var loadedLabels = JsonConvert.DeserializeObject<List<KanbanLabel>>(labelsJson);
                _labels = loadedLabels ?? new List<KanbanLabel>();

                // Load priorities for this board
                string prioritiesJson = _dataProvider.LoadPriorities(boardId);
                var loadedPriorities = JsonConvert.DeserializeObject<List<KanbanPriority>>(prioritiesJson);
                _priorities = loadedPriorities ?? new List<KanbanPriority>();

                // Create default priorities if none exist
                if (_priorities.Count == 0)
                {
                    CreateDefaultPriorities(boardId);
                }

                // Load swimlanes for this board
                string swimlanesJson = _dataProvider.LoadSwimlanesForBoard(boardId);
                var loadedSwimlanes = JsonConvert.DeserializeObject<List<KanbanSwimlane>>(swimlanesJson);
                _swimlanes = loadedSwimlanes ?? new List<KanbanSwimlane>();

                // Enable swimlanes based on board setting
                _swimlanesEnabled = board?.swimlanesEnabled ?? false;

                // Load all salespeople (for board settings)
                string allSalespeopleJson = _dataProvider.LoadAllSalespeople();
                _allSalespeople = JsonConvert.DeserializeObject<List<Salesperson>>(allSalespeopleJson) ?? new List<Salesperson>();

                // Load salespeople assigned to this board
                string boardSalespeopleJson = _dataProvider.LoadSalespeopleForBoard(boardId);
                _boardSalespeople = JsonConvert.DeserializeObject<List<Salesperson>>(boardSalespeopleJson) ?? new List<Salesperson>();

                // Load labels for each card
                foreach (var card in _cards)
                {
                    string cardLabelsJson = _dataProvider.GetCardLabels(card.id);
                    var cardLabels = JsonConvert.DeserializeObject<List<KanbanLabel>>(cardLabelsJson);
                    card.labels = cardLabels ?? new List<KanbanLabel>();
                }

                // Update next card ID
                _nextCardId = 1;
                foreach (var card in _cards)
                {
                    if (card.id >= _nextCardId)
                        _nextCardId = card.id + 1;
                }

                // Load automation rules for each column
                foreach (var column in _columns)
                {
                    string rulesJson = _dataProvider.LoadAutomationRules(column.id);
                    if (!string.IsNullOrEmpty(rulesJson) && rulesJson != "[]")
                    {
                        column.automationRules = JsonConvert.DeserializeObject<List<object>>(rulesJson);
                    }
                }

                // Set as default board
                _dataProvider.SetDefaultBoard(boardId);

                // Update UI
                LoadBoard();

                // Raise event
                RaiseBoardSwitched(boardId, _currentBoardName);
            }
            catch (Exception ex)
            {
                SetError($"LoadBoardById error: {ex.Message}");
            }
        }

        private void CreateDefaultColumns(string boardId)
        {
            try
            {
                var defaults = new[] {
                    new KanbanColumn { id = $"{boardId}_todo", title = "To Do", displayOrder = 0 },
                    new KanbanColumn { id = $"{boardId}_inprogress", title = "In Progress", displayOrder = 1 },
                    new KanbanColumn { id = $"{boardId}_done", title = "Done", displayOrder = 2 }
                };

                foreach (var col in defaults)
                {
                    col.wipLimit = 0;
                    col.headerColor = "#f5f5f5";
                    col.headerTextColor = "#333333";
                    col.isCollapsed = false;
                    col.description = "";
                    col.automationRules = new List<object>();
                    _columns.Add(col);
                    _dataProvider.SaveColumn(col.id, col.title, col.displayOrder, col.wipLimit,
                        col.headerColor, col.headerTextColor, col.isCollapsed, col.description, boardId);
                }
            }
            catch (Exception ex)
            {
                SetError($"CreateDefaultColumns error: {ex.Message}");
            }
        }

        private void CreateDefaultPriorities(string boardId)
        {
            try
            {
                var defaults = new[] {
                    new KanbanPriority { id = "high", name = "High", color = "#c62828", bgColor = "#ffebee", order = 1 },
                    new KanbanPriority { id = "normal", name = "Normal", color = "#ef6c00", bgColor = "#fff3e0", order = 2 },
                    new KanbanPriority { id = "low", name = "Low", color = "#2e7d32", bgColor = "#e8f5e9", order = 3 }
                };

                foreach (var priority in defaults)
                {
                    _priorities.Add(priority);
                    _dataProvider.SavePriority(priority.id, priority.name, priority.color, priority.bgColor, priority.order, boardId);
                }
            }
            catch (Exception ex)
            {
                SetError($"CreateDefaultPriorities error: {ex.Message}");
            }
        }

        internal void SetError(string error)
        {
            _lastError = error ?? string.Empty;
            RaiseErrorOccurred(_lastError);
        }

        #endregion

        #region Event Raising Methods

        private void RaiseControlReady()
        {
            if (ControlReady != null)
            {
                try { ControlReady(); } catch { }
            }
        }

        private void RaiseErrorOccurred(string errorMessage)
        {
            if (ErrorOccurred != null)
            {
                try { ErrorOccurred(errorMessage ?? string.Empty); } catch { }
            }
        }

        private void RaiseNavigationCompleted(string url, bool success)
        {
            if (NavigationCompleted != null)
            {
                try { NavigationCompleted(url ?? string.Empty, success); } catch { }
            }
        }

        private void RaiseNavigationStarting(string url)
        {
            if (NavigationStarting != null)
            {
                try { NavigationStarting(url ?? string.Empty); } catch { }
            }
        }

        private void RaiseCardSelected(int cardId, string columnId)
        {
            if (CardSelected != null)
            {
                try { CardSelected(cardId, columnId ?? string.Empty); } catch { }
            }
        }

        private void RaiseCardDoubleClick(int cardId)
        {
            if (CardDoubleClick != null)
            {
                try { CardDoubleClick(cardId); } catch { }
            }
        }

        private void RaiseCardMoved(int cardId, string sourceColumnId, string targetColumnId, int newIndex)
        {
            if (CardMoved != null)
            {
                try { CardMoved(cardId, sourceColumnId ?? "", targetColumnId ?? "", newIndex); } catch { }
            }
        }

        private void RaiseCardAdded(int cardId, string columnId)
        {
            if (CardAdded != null)
            {
                try { CardAdded(cardId, columnId ?? string.Empty); } catch { }
            }
        }

        private void RaiseCardRemoved(int cardId)
        {
            if (CardRemoved != null)
            {
                try { CardRemoved(cardId); } catch { }
            }
        }

        private void RaiseCardUpdated(int cardId)
        {
            if (CardUpdated != null)
            {
                try { CardUpdated(cardId); } catch { }
            }
        }

        private void RaiseBoardLoaded()
        {
            if (BoardLoaded != null)
            {
                try { BoardLoaded(); } catch { }
            }
        }

        private void RaiseDataSaved(bool success)
        {
            if (DataSaved != null)
            {
                try { DataSaved(success); } catch { }
            }
        }

        private void RaiseDataLoaded(bool success, int recordCount)
        {
            if (DataLoaded != null)
            {
                try { DataLoaded(success, recordCount); } catch { }
            }
        }

        private void RaiseColumnAdded(string columnId)
        {
            if (ColumnAdded != null)
            {
                try { ColumnAdded(columnId ?? string.Empty); } catch { }
            }
        }

        private void RaiseColumnRemoved(string columnId)
        {
            if (ColumnRemoved != null)
            {
                try { ColumnRemoved(columnId ?? string.Empty); } catch { }
            }
        }

        private void RaiseColumnUpdated(string columnId)
        {
            if (ColumnUpdated != null)
            {
                try { ColumnUpdated(columnId ?? string.Empty); } catch { }
            }
        }

        private void RaiseWipLimitExceeded(string columnId, int currentCount, int limit)
        {
            if (WipLimitExceeded != null)
            {
                try { WipLimitExceeded(columnId ?? string.Empty, currentCount, limit); } catch { }
            }
        }

        private void RaiseBoardSwitched(string boardId, string boardName)
        {
            if (BoardSwitched != null)
            {
                try { BoardSwitched(boardId ?? string.Empty, boardName ?? string.Empty); } catch { }
            }
        }

        private void RaiseBoardCreated(string boardId, string boardName)
        {
            if (BoardCreated != null)
            {
                try { BoardCreated(boardId ?? string.Empty, boardName ?? string.Empty); } catch { }
            }
        }

        private void RaiseBoardRenamed(string boardId, string oldName, string newName)
        {
            if (BoardRenamed != null)
            {
                try { BoardRenamed(boardId ?? string.Empty, oldName ?? string.Empty, newName ?? string.Empty); } catch { }
            }
        }

        private void RaiseBoardDeleted(string boardId)
        {
            if (BoardDeleted != null)
            {
                try { BoardDeleted(boardId ?? string.Empty); } catch { }
            }
        }

        private void RaiseBoardListChanged(int boardCount)
        {
            if (BoardListChanged != null)
            {
                try { BoardListChanged(boardCount); } catch { }
            }
        }

        private void RaiseLabelCreated(string labelId, string labelName)
        {
            if (LabelCreated != null)
            {
                try { LabelCreated(labelId ?? string.Empty, labelName ?? string.Empty); } catch { }
            }
        }

        private void RaiseLabelUpdated(string labelId, string labelName)
        {
            if (LabelUpdated != null)
            {
                try { LabelUpdated(labelId ?? string.Empty, labelName ?? string.Empty); } catch { }
            }
        }

        private void RaiseLabelDeleted(string labelId)
        {
            if (LabelDeleted != null)
            {
                try { LabelDeleted(labelId ?? string.Empty); } catch { }
            }
        }

        private void RaiseOrderDetailsViewed(string cardId, int orderId)
        {
            if (OrderDetailsViewed != null)
            {
                try { OrderDetailsViewed(cardId ?? string.Empty, orderId); } catch { }
            }
        }

        #endregion

        #region Cleanup

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_webView != null)
                {
                    _webView.Dispose();
                    _webView = null;
                }

                if (_dataProvider != null)
                {
                    _dataProvider.Dispose();
                    _dataProvider = null;
                }
            }

            base.Dispose(disposing);
        }

        #endregion
    }
}
