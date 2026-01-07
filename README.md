# WebView KanBan COM Control

[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](https://opensource.org/licenses/MIT)
[![.NET Framework](https://img.shields.io/badge/.NET%20Framework-4.7.2-blue.svg)](https://dotnet.microsoft.com/download/dotnet-framework)
[![WebView2](https://img.shields.io/badge/WebView2-Chromium-green.svg)](https://developer.microsoft.com/en-us/microsoft-edge/webview2/)

A feature-rich Kanban Board COM Control for Clarion applications, built with WebView2, SQLite, and DevExtreme.

## Overview

WebKanBanCOM is a modern Kanban board component designed specifically for integration with Clarion applications. It combines the power of Microsoft's WebView2 (Chromium-based browser engine) with a rich JavaScript UI to deliver a responsive, feature-complete Kanban experience within your Clarion applications.

### Key Highlights

- **Modern UI** - Beautiful, responsive Kanban interface using DevExtreme
- **WebView2 Powered** - Chromium-based rendering for modern web standards support
- **SQLite Persistence** - Built-in database support for card and board storage
- **RegFree COM** - Manifest-based COM registration (no registry pollution)
- **Full Clarion Integration** - Complete COM interface with events, properties, and methods

## Screenshots

> *Screenshots coming soon. The control features a modern Kanban board interface with drag-and-drop cards, customizable columns, swimlanes, and a rich toolbar for filtering and searching.*

<!-- Add screenshots here:
![Kanban Board Overview](docs/images/screenshot-main.png)
![Card Details](docs/images/screenshot-card.png)
-->

## Features

### Board Management
- Multiple boards with easy switching
- Create, rename, duplicate, and delete boards
- Per-board settings and configurations

### Column Management
- Add, remove, and reorder columns via drag-and-drop
- Work-in-Progress (WIP) limits with visual warnings
- Collapsible columns
- Custom column colors

### Card Features
- Drag-and-drop between columns
- Multi-select cards (Ctrl+Click, Shift+Click for range)
- Bulk operations on selected cards
- Card properties:
  - Title and description
  - Priority levels (High, Normal, Low) with custom colors
  - Due dates with overdue highlighting
  - Custom card colors
  - Labels/tags system
  - Swimlane assignment
  - Salesperson assignment

### Search & Filtering
- Search by title, description, or labels
- Filter by priority
- Filter by labels
- Past due date filtering

### Data Persistence
- SQLite database storage
- Automatic table creation
- Database password support
- Import/export capabilities

## Prerequisites

### Runtime Requirements
- **Windows 10/11** (or Windows Server 2016+)
- **[WebView2 Runtime](https://developer.microsoft.com/en-us/microsoft-edge/webview2/)** - Usually pre-installed on Windows 10/11
- **Clarion 10+** (tested with Clarion 11)

### Development Requirements
- **.NET Framework 4.7.2 SDK**
- **Visual Studio 2019/2022** or **MSBuild**
- **NuGet** for package restoration

## Installation

### For Clarion Developers

1. Copy the contents of the `Clarion/` folder to your Clarion accessory folder or application directory:
   ```
   Clarion/
   ├── WebKanBanCOM.dll          # Main COM control
   ├── WebKanBanCOM.manifest     # COM manifest (RegFree)
   ├── wwwroot/                  # Web assets (required)
   ├── Microsoft.Web.WebView2.*.dll
   ├── Newtonsoft.Json.dll
   ├── System.Data.SQLite.dll
   └── x86/SQLite.Interop.dll    # Native SQLite (32-bit)
   ```

2. Add the control to your Clarion application:
   - Import the COM control using the Clarion OLE/COM interface
   - ProgID: `WebKanBanCOM.WebKanBanCOMControl`

3. Ensure the `wwwroot` folder is in the same directory as the DLL.

### Building from Source

1. Clone the repository:
   ```bash
   git clone https://github.com/peterparker57/WebView-KanBan-COM-Control.git
   cd WebView-KanBan-COM-Control
   ```

2. Restore NuGet packages:
   ```bash
   nuget restore WebKanBanCOM.csproj
   ```

3. Build the project:
   ```bash
   msbuild WebKanBanCOM.csproj /p:Configuration=Release /p:Platform=x86
   ```

4. The output will be in the `Clarion/` folder, ready for deployment.

## Quick Start

### Basic Usage in Clarion

```clarion
! Declare the control
KanbanControl  &IWebKanBanCOMControl

! Create and initialize
KanbanControl &= CREATE(IWebKanBanCOMControl, 'WebKanBanCOM.WebKanBanCOMControl')

! Set database path
KanbanControl.DatabasePath = '.\kanban.db'

! Load database (creates tables if needed)
KanbanControl.LoadDatabase()

! Navigate to load the UI
KanbanControl.Navigate()
```

### Adding a Card Programmatically

```clarion
! Add a new card
KanbanControl.AddCard('New Task', 'todo', 'normal', '#1976d2', '', 'default')
```

### Handling Events

```clarion
! Handle card selection
KanbanControl::CardSelected PROCEDURE(cardId)
  MESSAGE('Card selected: ' & cardId)
```

## COM Interface Reference

### Key Properties

| Property | Type | Description |
|----------|------|-------------|
| `IsReady` | BOOL | True when WebView2 is initialized |
| `DatabasePath` | STRING | Path to SQLite database file |
| `CurrentBoardId` | STRING | ID of the currently active board |
| `SelectedCardId` | STRING | ID of the selected card |
| `CardsJson` | STRING | JSON array of all cards |
| `ColumnsJson` | STRING | JSON array of all columns |
| `BoardsJson` | STRING | JSON array of all boards |

### Key Methods

| Method | Description |
|--------|-------------|
| `Navigate()` | Load the Kanban UI |
| `LoadDatabase()` | Load data from SQLite database |
| `SaveDatabase()` | Save current state to database |
| `AddCard(title, column, priority, color, dueDate, swimlane)` | Add a new card |
| `UpdateCard(id, title, column, priority, color, dueDate, swimlane)` | Update existing card |
| `RemoveCard(id)` | Delete a card |
| `MoveCard(id, newColumn, newOrder)` | Move card to different column |
| `AddColumn(id, title, order)` | Add a new column |
| `SetColumnWipLimit(columnId, limit)` | Set WIP limit for column |
| `SwitchBoard(boardId)` | Switch to a different board |
| `CreateBoard(name)` | Create a new board |
| `Search(query)` | Search cards |
| `ClearSearch()` | Clear search filter |

### Events

| Event | Parameters | Description |
|-------|------------|-------------|
| `ControlReady` | - | WebView2 initialization complete |
| `CardSelected` | cardId | User selected a card |
| `CardDoubleClick` | cardId | User double-clicked a card |
| `CardMoved` | cardId, fromColumn, toColumn, newOrder | Card was moved |
| `CardAdded` | cardId | New card was created |
| `CardRemoved` | cardId | Card was deleted |
| `BoardSwitched` | boardId | User switched boards |
| `WipLimitExceeded` | columnId, currentCount, limit | WIP limit exceeded |
| `ErrorOccurred` | message | An error occurred |

## Database Schema

The control automatically creates the following tables:

```sql
CREATE TABLE KanbanCards (
    id INTEGER PRIMARY KEY,
    title TEXT NOT NULL,
    [column] TEXT NOT NULL DEFAULT 'todo',
    priority TEXT DEFAULT 'normal',
    color TEXT DEFAULT '#1976d2',
    dueDate TEXT,
    swimlane TEXT,
    [order] INTEGER DEFAULT 0,
    description TEXT,
    salespersonId INTEGER DEFAULT NULL
);

CREATE TABLE KanbanBoards (
    id TEXT PRIMARY KEY,
    name TEXT NOT NULL,
    isDefault INTEGER DEFAULT 0,
    createdAt TEXT,
    updatedAt TEXT
);

CREATE TABLE KanbanColumns (
    id TEXT PRIMARY KEY,
    boardId TEXT,
    title TEXT NOT NULL,
    [order] INTEGER DEFAULT 0,
    wipLimit INTEGER DEFAULT 0,
    color TEXT
);

CREATE TABLE KanbanLabels (
    id TEXT PRIMARY KEY,
    boardId TEXT,
    name TEXT NOT NULL,
    color TEXT DEFAULT '#1976d2'
);
```

## Project Structure

```
WebKanBanCOM/
├── WebKanBanCOM.csproj           # Main project file
├── WebKanBanCOMControl.cs        # Main control implementation
├── IWebKanBanCOMControl.cs       # COM interface definition
├── IWebKanBanCOMControlEvents.cs # COM events interface
├── Properties/
│   └── AssemblyInfo.cs           # Assembly metadata & GUIDs
├── Data/
│   └── SqliteDataProvider.cs     # SQLite database operations
├── wwwroot/                      # Frontend web assets
│   ├── controls/webkanbancom/
│   │   ├── index.html            # Main HTML template
│   │   └── app.js                # JavaScript application logic
│   ├── css/
│   │   ├── styles.css            # Base styles
│   │   └── kanban.css            # Kanban-specific styles
│   └── js/
│       ├── dx.all.js             # DevExtreme library
│       └── jquery.min.js         # jQuery
├── Clarion/                      # Deployment output
├── SampleData/                   # Sample database scripts
└── docs/                         # Documentation
```

## Technologies

- **C# / .NET Framework 4.7.2** - COM control backend
- **WebView2** - Chromium-based browser engine
- **DevExtreme** - UI component library (Kanban widget)
- **SQLite** - Embedded database
- **jQuery** - DOM manipulation (DevExtreme dependency)
- **HTML5 / CSS3 / JavaScript** - Frontend UI

## Contributing

Contributions are welcome! Please feel free to submit a Pull Request.

1. Fork the repository
2. Create your feature branch (`git checkout -b feature/AmazingFeature`)
3. Commit your changes (`git commit -m 'Add some AmazingFeature'`)
4. Push to the branch (`git push origin feature/AmazingFeature`)
5. Open a Pull Request

## License

This project is licensed under the MIT License - see the [LICENSE](LICENSE) file for details.

## Acknowledgments

- [DevExtreme](https://js.devexpress.com/) - Excellent UI component library
- [WebView2](https://developer.microsoft.com/en-us/microsoft-edge/webview2/) - Modern browser control
- [SQLite](https://www.sqlite.org/) - Reliable embedded database
- The Clarion development community
