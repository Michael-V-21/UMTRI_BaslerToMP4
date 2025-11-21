Option Strict On
Option Explicit On

Imports System.Data.Common
Imports System.Data.SqlClient
Imports System.Security.Cryptography

''' <summary>
''' This class encapsulates the code needed to connect to SQL Server or Access databases.
''' Use the one-argument constructor to connect to an Access database (Filename)
''' Use the two-argument constructor to connect to a SQL Server database (Server, Database)
''' </summary>
''' <remarks></remarks>
Public Class DbConn
    Implements IDisposable
    Private DataCon As DbConnection
    Private DBConnectionOpen As Boolean = False
    Private mAllowApplicationUser As Boolean = False

    ''' <summary>
    ''' When True, users can connect to selected databases as the read-only "Application" user
    ''' </summary>
    ''' <value></value>
    ''' <returns></returns>
    ''' <remarks></remarks>
    Public Property AllowApplicationUser() As Boolean
        Get
            Return mAllowApplicationUser
        End Get
        Set(ByVal value As Boolean)
            mAllowApplicationUser = value
        End Set
    End Property

    Public Property ServerName As String
    Public Property DatabaseName As String

    ''' <summary>
    ''' Submits a SQL query to an Access database
    ''' </summary>
    ''' <param name="sql">The SQL query</param>
    ''' <returns>A datatable (result set) containing the data requested by the query; returns Nothing if there is a SQL error.</returns>
    ''' <remarks>Use for SELECT queries; use ExecuteSQL for action queries.
    ''' This function does not permanently change whether the connection is open or not.
    ''' If the connection is already open, it gets the data and leaves it open.
    ''' If the connection is closed, it opens it, gets the data, and closes it again.
    ''' </remarks>
    Public Function GetDataTable(ByVal sql As String) As DataTable
        Dim rsData As New DataTable()
        ' 
        Dim ConnectionWasAlreadyOpen As Boolean = DBConnectionOpen
        If Not ConnectionWasAlreadyOpen Then OpenDatabaseConnection()
        If DBConnectionOpen Then
            Dim cmd As DbCommand = DataCon.CreateCommand
            cmd.CommandType = CommandType.Text
            cmd.CommandTimeout = 600
            cmd.CommandText = sql
            Try
                Dim rdr As DbDataReader = cmd.ExecuteReader()
                rsData.Load(rdr, LoadOption.Upsert)
                rdr.Close()
                rdr = Nothing
            Catch ex As Exception
                Throw New System.Exception(ex.Message, ex)
                GetDataTable = Nothing
                Exit Function
            End Try
            GetDataTable = rsData
        Else
            GetDataTable = Nothing
        End If

        'leave the connection open
        'If Not ConnectionWasAlreadyOpen Then CloseDatabaseConnection()
    End Function

    Public Function GetDataReader(ByVal sql As String) As SqlDataReader
        Dim ConnectionWasAlreadyOpen As Boolean = DBConnectionOpen
        If Not ConnectionWasAlreadyOpen Then OpenDatabaseConnection()

        Dim cmd As SqlCommand = CType(DataCon.CreateCommand, SqlCommand)
        cmd.CommandType = CommandType.Text
        cmd.CommandText = sql
        Return cmd.ExecuteReader()

        'leave the connection open
        'If Not ConnectionWasAlreadyOpen Then CloseDatabaseConnection()
    End Function

    ''' <summary>
    ''' Executes a SQL action query (INSERT, UPDATE, DELETE, CREATE, etc.)
    ''' </summary>
    ''' <param name="sql">The text of the SQL action query</param>
    ''' <remarks>Use for action queries; use GetDataTable for SELECT queries
    ''' This sub does not permanently change whether the connection is open or not.
    ''' If the connection is already open, it gets the data and leaves it open.
    ''' If the connection is closed, it opens it, gets the data, and closes it again.
    ''' </remarks>
    Public Function ExecuteSQL(ByVal sql As String) As Integer
        Dim rc As Integer = 0
        Dim ConnectionWasAlreadyOpen As Boolean = DBConnectionOpen
        If Not ConnectionWasAlreadyOpen Then OpenDatabaseConnection()
        If DBConnectionOpen Then
            Dim cmd As DbCommand = DataCon.CreateCommand
            cmd.CommandType = CommandType.Text
            cmd.CommandTimeout = 300
            cmd.CommandText = sql
            rc = cmd.ExecuteNonQuery()
        End If
        Return rc
        'leave the connection open
        'If Not ConnectionWasAlreadyOpen Then CloseDatabaseConnection()
    End Function


    ''' <summary>
    ''' Creates a new connection to an Access database
    ''' </summary>
    ''' <param name="FileName">The full path of the Access file</param>
    ''' <remarks></remarks>
    Public Sub New(ByVal FileName As String)
        'Provider=Microsoft.ACE.OLEDB.12.0;Data Source=C:\myFolder\myAccess2007file.accdb;Persist Security Info=False;
        Dim fileData As System.IO.FileInfo = My.Computer.FileSystem.GetFileInfo(FileName)
        DataCon = New OleDb.OleDbConnection
        Dim csb As OleDb.OleDbConnectionStringBuilder = New OleDb.OleDbConnectionStringBuilder
        csb.ConnectionString = "Data Source=" & FileName
        Select Case fileData.Extension.ToLower
            Case ".mdb" : csb.Add("Provider", "Microsoft.Jet.Oledb.4.0")
            Case ".accdb" : csb.Add("Provider", "Microsoft.ACE.OLEDB.12.0")
        End Select
        DataCon.ConnectionString = csb.ConnectionString
        Try
            DataCon.Open()
            DataCon.Close()
        Catch ex As Exception
            Throw New System.Exception("Unable to connect to database.", ex.InnerException)
        End Try
    End Sub

    ''' <summary>
    ''' Connects to a SQL Server database
    ''' </summary>
    ''' <param name="pServerName">SQL Server server</param>
    ''' <param name="pDatabaseName">Default database</param>
    ''' <remarks></remarks>
    Public Sub New(ByVal pServerName As String, ByVal pDatabaseName As String, Optional ByVal ConnTimeout As Integer = 5)
        DataCon = New SqlConnection()
        Dim csb As SqlConnectionStringBuilder = New SqlConnectionStringBuilder
        csb.DataSource = pServerName
        csb.InitialCatalog = pDatabaseName
        csb.IntegratedSecurity = True
        csb.MultipleActiveResultSets = False
        csb.ConnectTimeout = ConnTimeout
        DataCon.ConnectionString = csb.ConnectionString
        Try
            DataCon.Open()
            DBConnectionOpen = True

            'DataCon.Close()
            ServerName = pServerName
            DatabaseName = pDatabaseName
        Catch ex As Exception
            'MsgBox("Failed to connect to database " & pDatabaseName & " on server " & pServerName)
            'Exit Sub
            csb.IntegratedSecurity = False
            csb.UserID = "Application"
            csb.Password = "d2a4s1!"
            DataCon.ConnectionString = csb.ConnectionString
            Try
                DataCon.Open()
            Catch ex2 As Exception
                Throw New System.Exception("Unable to connect to database.", ex.InnerException)
                Exit Sub
            End Try
        End Try
    End Sub


    ''' <summary>
    ''' Makes certain that the database connection is closed when the object is destroyed
    ''' </summary>
    ''' <remarks></remarks>
    Protected Overrides Sub finalize()
        Try
            DataCon.Close()
        Catch ex As Exception

        End Try
    End Sub

    ''' <summary>
    ''' Opens a database connection to an access file
    ''' </summary>
    ''' <remarks>Since the procedures in this module share the "DataCon" DbConnection, it is impossible to open multiple connections using these procedures.</remarks>
    Public Sub OpenDatabaseConnection()
        If DBConnectionOpen Then Exit Sub
        Try
            DataCon.Open()
        Catch ex As Exception
            Throw New System.Exception("Error opening data connection.", ex.InnerException)
            DBConnectionOpen = False
            Exit Sub
        End Try
        DBConnectionOpen = True
    End Sub


    ''' <summary>
    ''' Closes the DataCon DbConnection
    ''' </summary>
    ''' <remarks>Note that the GetDataTable and ExecuteSQL procedures leave (or return) 
    ''' the connection to its previous open/close state. To keep the connection open while 
    ''' running several queries, call OpenDatabaseConnection before the queries and 
    ''' CloseDatabaseConnection after. When running one query at a time, there is no need 
    ''' to explicitly call either function, because GetDataTable and ExecuteSQL will open 
    ''' and close the database if it was closed to begin with.</remarks>
    Public Sub CloseDatabaseConnection()
        If Not DBConnectionOpen Then Exit Sub
        DataCon.Close()
        DBConnectionOpen = False
    End Sub


    Private disposedValue As Boolean = False        ' To detect redundant calls

    ' IDisposable
    Protected Overridable Sub Dispose(ByVal disposing As Boolean)
        If Not Me.disposedValue Then
            If disposing Then
                CloseDatabaseConnection()
            End If

            ' TODO: free shared unmanaged resources
        End If
        Me.disposedValue = True
    End Sub

#Region " IDisposable Support "
    ' This code added by Visual Basic to correctly implement the disposable pattern.
    Public Sub Dispose() Implements IDisposable.Dispose
        ' Do not change this code.  Put cleanup code in Dispose(ByVal disposing As Boolean) above.
        Dispose(True)
        GC.SuppressFinalize(Me)
    End Sub
#End Region

End Class
