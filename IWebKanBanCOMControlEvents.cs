using System;
using System.Runtime.InteropServices;

namespace WebKanBanCOM
{
    /// <summary>
    /// COM event interface for the WebKanBanCOM Control.
    /// This defines all events that can be fired to Clarion.
    /// </summary>
    [ComVisible(true)]
    [InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    [Guid("F65204F0-7B3E-42FB-BBC9-42D6E827D7E3")]
    public interface IWebKanBanCOMControlEvents
    {
        #region Base Events

        /// <summary>
        /// Fired when WebView2 is fully initialized and ready for use.
        /// </summary>
        [DispId(1)]
        void ControlReady();

        /// <summary>
        /// Fired when an error occurs.
        /// </summary>
        /// <param name="errorMessage">Description of the error</param>
        [DispId(2)]
        void ErrorOccurred(string errorMessage);

        /// <summary>
        /// Fired when navigation completes.
        /// </summary>
        /// <param name="url">The URL that was navigated to</param>
        /// <param name="success">Whether navigation succeeded</param>
        [DispId(3)]
        void NavigationCompleted(string url, bool success);

        /// <summary>
        /// Fired when navigation starts.
        /// </summary>
        /// <param name="url">The URL being navigated to</param>
        [DispId(4)]
        void NavigationStarting(string url);

        #endregion

        #region Kanban Events

        /// <summary>
        /// Fired when a card is selected.
        /// </summary>
        /// <param name="cardId">The ID of the selected card</param>
        /// <param name="columnId">The column ID where the card is located</param>
        [DispId(10)]
        void CardSelected(int cardId, string columnId);

        /// <summary>
        /// Fired when a card is double-clicked.
        /// </summary>
        /// <param name="cardId">The ID of the double-clicked card</param>
        [DispId(11)]
        void CardDoubleClick(int cardId);

        /// <summary>
        /// Fired when a card is moved to a different column or position.
        /// </summary>
        /// <param name="cardId">The ID of the moved card</param>
        /// <param name="sourceColumnId">The original column ID</param>
        /// <param name="targetColumnId">The new column ID</param>
        /// <param name="newIndex">The new position within the column</param>
        [DispId(12)]
        void CardMoved(int cardId, string sourceColumnId, string targetColumnId, int newIndex);

        /// <summary>
        /// Fired when a card is added.
        /// </summary>
        /// <param name="cardId">The ID of the new card</param>
        /// <param name="columnId">The column ID where the card was added</param>
        [DispId(13)]
        void CardAdded(int cardId, string columnId);

        /// <summary>
        /// Fired when a card is removed.
        /// </summary>
        /// <param name="cardId">The ID of the removed card</param>
        [DispId(14)]
        void CardRemoved(int cardId);

        /// <summary>
        /// Fired when a card is updated.
        /// </summary>
        /// <param name="cardId">The ID of the updated card</param>
        [DispId(15)]
        void CardUpdated(int cardId);

        /// <summary>
        /// Fired when the board data is fully loaded.
        /// </summary>
        [DispId(16)]
        void BoardLoaded();

        /// <summary>
        /// Fired when data is saved to the database.
        /// </summary>
        /// <param name="success">Whether the save was successful</param>
        [DispId(17)]
        void DataSaved(bool success);

        /// <summary>
        /// Fired when data is loaded from the database.
        /// </summary>
        /// <param name="success">Whether the load was successful</param>
        /// <param name="recordCount">Number of records loaded</param>
        [DispId(18)]
        void DataLoaded(bool success, int recordCount);

        #endregion

        #region Column Events

        /// <summary>
        /// Fired when a column is added to the board.
        /// </summary>
        /// <param name="columnId">The ID of the new column</param>
        [DispId(20)]
        void ColumnAdded(string columnId);

        /// <summary>
        /// Fired when a column is removed from the board.
        /// </summary>
        /// <param name="columnId">The ID of the removed column</param>
        [DispId(21)]
        void ColumnRemoved(string columnId);

        /// <summary>
        /// Fired when a column's settings are updated.
        /// </summary>
        /// <param name="columnId">The ID of the updated column</param>
        [DispId(22)]
        void ColumnUpdated(string columnId);

        /// <summary>
        /// Fired when a column exceeds its WIP limit.
        /// This is a soft warning - cards can still be added.
        /// </summary>
        /// <param name="columnId">The column ID that exceeded its limit</param>
        /// <param name="currentCount">The current number of cards in the column</param>
        /// <param name="limit">The WIP limit that was exceeded</param>
        [DispId(23)]
        void WipLimitExceeded(string columnId, int currentCount, int limit);

        /// <summary>
        /// Fired when columns are reordered via drag-and-drop.
        /// </summary>
        /// <param name="columnIdsJson">JSON array of column IDs in new order</param>
        [DispId(24)]
        void ColumnReordered(string columnIdsJson);

        #endregion

        #region Board Events

        /// <summary>
        /// Fired when the active board is switched.
        /// </summary>
        /// <param name="boardId">The new active board ID</param>
        /// <param name="boardName">The new active board name</param>
        [DispId(30)]
        void BoardSwitched(string boardId, string boardName);

        /// <summary>
        /// Fired when a new board is created.
        /// </summary>
        /// <param name="boardId">The new board ID</param>
        /// <param name="boardName">The new board name</param>
        [DispId(31)]
        void BoardCreated(string boardId, string boardName);

        /// <summary>
        /// Fired when a board is renamed.
        /// </summary>
        /// <param name="boardId">The renamed board ID</param>
        /// <param name="oldName">The previous name</param>
        /// <param name="newName">The new name</param>
        [DispId(32)]
        void BoardRenamed(string boardId, string oldName, string newName);

        /// <summary>
        /// Fired when a board is deleted.
        /// </summary>
        /// <param name="boardId">The deleted board ID</param>
        [DispId(33)]
        void BoardDeleted(string boardId);

        /// <summary>
        /// Fired when the board list changes (create, delete, reorder).
        /// </summary>
        /// <param name="boardCount">Total number of boards</param>
        [DispId(34)]
        void BoardListChanged(int boardCount);

        #endregion

        #region Label Events

        /// <summary>
        /// Fired when a new label is created.
        /// </summary>
        /// <param name="labelId">The new label ID</param>
        /// <param name="labelName">The new label name</param>
        [DispId(40)]
        void LabelCreated(string labelId, string labelName);

        /// <summary>
        /// Fired when a label is updated.
        /// </summary>
        /// <param name="labelId">The updated label ID</param>
        /// <param name="labelName">The updated label name</param>
        [DispId(41)]
        void LabelUpdated(string labelId, string labelName);

        /// <summary>
        /// Fired when a label is deleted.
        /// </summary>
        /// <param name="labelId">The deleted label ID</param>
        [DispId(42)]
        void LabelDeleted(string labelId);

        #endregion

        #region Order Events

        /// <summary>
        /// Fired when order details are viewed for a card.
        /// </summary>
        /// <param name="cardId">The card ID whose order was viewed</param>
        /// <param name="orderId">The order ID that was viewed</param>
        [DispId(50)]
        void OrderDetailsViewed(string cardId, int orderId);

        #endregion
    }
}
