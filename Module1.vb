Imports System.Drawing.Imaging
Imports System.Runtime.InteropServices
Imports System.IO
Imports Emgu.CV
Imports Emgu.CV.CvEnum

Module Module1
    Public pubDB As DbConn

    Public numFileFrames As Double
    Public totalFrames As Double
    Public mode As UInt16

    Public CAP_PROP_BACKEND As Integer = 42
    Public CAP_ANY As Integer = 0
    Public CAP_DSHOW As Integer = 700
    Public CAP_MSMF As Integer = 1400
    Public CAP_GSTREAMER As Integer = 1800
    Public CAP_FFMPEG As Integer = 1900
    Public PixelType_BayerRG8 As UInt64 = 17301513
    Public PixelType_BayerBG8 As UInt64 = 17301515
    Public PixelType_Mono8 As UInt64 = 17301505
    Public CV_BayerRG2RGB_EA As Integer = 135
    Public CV_BayerBG2RGB_EA As Integer = 137

    Public dbSvr As String = ""
    Public dbName As String = ""

    Public mBHInitTimestamp As UInt64
    Public mBHPixType As String
    Public mBHFilesize As ULong
    Public mBHWidth As UShort
    Public mBHHeight As UShort
    Public mBHFramelength As ULong
    Public mBHFrames As ULong
    Public mBHEndTimestamp As UInt64
    Public time_div As UInt32 = 1000
    Public gctm As Long

    Public gMinFramePercent As UShort
    Public gMaxFramePercent As UShort

    Public DTfileCatalog As DataTable

    Public Class RecursiveFileProcessor
        ' Process all files in the directory passed in, recurse on any directories 
        ' that are found, and process the files they contain.
        Public Shared Sub ProcessDirectory(ByVal srcDir As String,
                                           ByVal tgtDir As String,
                                           ByVal ofps As UInt16,
                                           ByVal codecSel As String,
                                           ByVal minFramePC As UInt16,
                                           ByVal maxFramePC As UInt16)
            ' For this program we are only interested in *Basler*Out*.bin files
            Dim fileEntries As String() = Directory.GetFiles(srcDir, "*Basler*Out*.bin")

            ' Process the list of files found in the directory.
            Dim fileName As String
            For Each fileName In fileEntries
                ProcessFile(fileName, tgtDir, ofps, codecSel, minFramePC, maxFramePC)
            Next fileName

            ' Recurse into subdirectories of this directory.
            Dim subdirectoryEntries As String() = Directory.GetDirectories(srcDir)
            Dim subdirectory As String
            For Each subdirectory In subdirectoryEntries
                ProcessDirectory(subdirectory, tgtDir, ofps, codecSel, minFramePC, maxFramePC)
            Next subdirectory

        End Sub

        ' Program specific logic for processing the files that are found.
        Public Shared Sub ProcessFile(ByVal path As String,
                                      ByVal tgtDir As String,
                                      ByVal ofps As UInt16,
                                      ByVal codecSel As String,
                                      minFramePC As UInt16,
                                      maxFramePC As UInt16)
            GetBaslerHeader(path)

            time_div = 1000

            If (mBHEndTimestamp >= mBHInitTimestamp) Then
                ' Calculate the output frames per seconds to the actual frames per second in the source file
                Dim vidDurSecs As UInt32 = (mBHEndTimestamp - mBHInitTimestamp)
                vidDurSecs = (vidDurSecs / time_div)
                ofps = mBHFrames / vidDurSecs

                If ofps > 0 Then
                    CompressBaslerFile(path, tgtDir, ofps, codecSel, minFramePC, maxFramePC)
                Else
                    Console.WriteLine("---  Invalid output frames per second, skipping this file  --- calc FPS : " & ofps)
                    Console.WriteLine(DateTime.Now.ToString("yyyy/MM/dd HH:mm:ss"))
                End If

            Else
                Console.WriteLine("---  End time < Init time in Basler video, skipping this file  --- END : " & mBHEndTimestamp & " <  INIT : " & mBHInitTimestamp)
                Console.WriteLine(DateTime.Now.ToString("yyyy/MM/dd HH:mm:ss"))
            End If
        End Sub
    End Class
    Public Enum FileSystemObject
        InvalidPath
        Directory
        File
    End Enum
    Public Function WhatIsThisThing(path As String) As FileSystemObject
        If Directory.Exists(path) Then
            Return FileSystemObject.Directory
        ElseIf File.Exists(path) Then
            Return FileSystemObject.File
        Else
            Return FileSystemObject.InvalidPath
        End If
    End Function
    Public Function GetMatFromMonoImage(image As Byte(), rows As UInt16, cols As UInt16) As OpenCvSharp.Mat

        Dim srcbmp = New Drawing.Bitmap(cols, rows, PixelFormat.Format8bppIndexed)
        Dim srcbmpData As Drawing.Imaging.BitmapData

        ' lock the bits
        Dim srcbmprect As System.Drawing.Rectangle =
                New System.Drawing.Rectangle(0, 0, srcbmp.Width, srcbmp.Height)
        srcbmpData = srcbmp.LockBits(srcbmprect, ImageLockMode.ReadWrite, srcbmp.PixelFormat)

        ' Convert the Bayer Image to an opencvsharp.Structure.Gray structure with a 1 channel Mat
        Dim mySize As New OpenCvSharp.Size(cols, rows)
        Dim scvBayerBGGRImage As OpenCvSharp.Mat = New OpenCvSharp.Mat(mySize, ImreadModes.Grayscale)
        Dim copylen As UInt64 = 0
        For i = 1 To rows
            copylen += cols
        Next i
        Marshal.Copy(image, 0, scvBayerBGGRImage.Data, copylen)

        srcbmp.UnlockBits(srcbmpData)

        Dim destbmp = New Drawing.Bitmap(cols, rows, PixelFormat.Format8bppIndexed)

        Dim destbmpData As Drawing.Imaging.BitmapData
        Dim destrect = New Drawing.Rectangle(0, 0, cols, rows)

        ' lock the bits
        Dim destbmprect As System.Drawing.Rectangle =
                New System.Drawing.Rectangle(0, 0, destbmp.Width, destbmp.Height)
        destbmpData = destbmp.LockBits(destrect, ImageLockMode.ReadWrite, destbmp.PixelFormat)

        ' convert the colors of the 1 channel Bayer MAT to 3 channel BGR 
        ' to facilitate the use of the opencvsharp.Write function with a 3 channel Mat, 
        'use the declaration to create enough space
        Dim dcvRgbImage As OpenCvSharp.Mat = New OpenCvSharp.Mat(mySize, ImreadModes.Grayscale)

        destbmp.UnlockBits(destbmpData)

        OpenCvSharp.Cv2.CvtColor(scvBayerBGGRImage, dcvRgbImage, 1)

        Return dcvRgbImage
    End Function
    Public Function GetMatFromColorImage(image As Byte(), width As Int32, height As Int32, pixelFormat As PixelFormat, nPixType As UInt64) As OpenCvSharp.Mat

        Dim srcbmp = New Drawing.Bitmap(width, height, pixelFormat)
        Dim srcbmpData As Drawing.Imaging.BitmapData

        ' lock the bits
        Dim srcbmprect As System.Drawing.Rectangle =
                New System.Drawing.Rectangle(0, 0, srcbmp.Width, srcbmp.Height)
        srcbmpData = srcbmp.LockBits(srcbmprect, ImageLockMode.ReadWrite, srcbmp.PixelFormat)

        ' Convert the Bayer Image to an opencvsharp.Structure.Gray structure with a 1 channel Mat
        Dim mySize As New OpenCvSharp.Size(width, height)
        Dim scvBayerBGGRImage As OpenCvSharp.Mat = New OpenCvSharp.Mat(mySize, ImreadModes.Grayscale)
        Marshal.Copy(image, 0, scvBayerBGGRImage.Data, image.Length)

        srcbmp.UnlockBits(srcbmpData)

        Dim destbmp = New Drawing.Bitmap(width, height, pixelFormat)

        Dim destbmpData As Drawing.Imaging.BitmapData
        Dim destrect = New Drawing.Rectangle(0, 0, width, height)

        ' lock the bits
        Dim destbmprect As System.Drawing.Rectangle =
                New System.Drawing.Rectangle(0, 0, destbmp.Width, destbmp.Height)
        destbmpData = destbmp.LockBits(destrect, ImageLockMode.ReadWrite, destbmp.PixelFormat)

        ' convert the colors of the 1 channel Bayer MAT to 3 channel BGR 
        ' to facilitate the use of the opencvsharp.Write function with a 3 channel Mat, 
        'use the declaration to create enough space
        Dim dcvRgbImage As OpenCvSharp.Mat = New OpenCvSharp.Mat(mySize, ImreadModes.Color)

        destbmp.UnlockBits(destbmpData)

        '// see http://docs.opencv.org/3.1.0/df/d4e/group__imgproc__c.html
        Dim conversionType As Integer = CV_BayerBG2RGB_EA
        If nPixType = PixelType_BayerBG8 Then
            conversionType = CV_BayerBG2RGB_EA
        ElseIf nPixType = PixelType_BayerRG8 Then
            conversionType = CV_BayerRG2RGB_EA
        End If

        OpenCvSharp.Cv2.CvtColor(scvBayerBGGRImage, dcvRgbImage, conversionType)

        Return dcvRgbImage
    End Function
    Public Function OpenEmguCVWriter(ByVal tgt As String,
                                     ByVal reqBackend As Object,
                                     ByVal reqCodec As ULong,
                                     ByVal outFps As UShort,
                                     ByVal ecvSize As Object,
                                     ByRef iVWOutputQuality As Double,
                                     ByRef iVWParallelEncodingStripes As Double) As Emgu.CV.VideoWriter
        Dim emguCV_VW As Emgu.CV.VideoWriter
        Dim rc As Boolean = True
        Dim actBe As Double

        Try
            emguCV_VW = New Emgu.CV.VideoWriter(tgt, reqBackend, reqCodec, outFps, ecvSize, True)

            ' check if the New() instance was opened, if not, explicitly try to open it.
            If (emguCV_VW IsNot Nothing) Then
                If (emguCV_VW.IsOpened() = False) Then
                    ' The OpenCV wrapper did not support opening with that backend, try to open with the default backend
                    WriteLog(" - Backend value not supported. " & reqBackend & " ")

                    emguCV_VW.Dispose()

                    WriteLog(" - Attempting opening output file with default backend. ")
                    emguCV_VW = New Emgu.CV.VideoWriter(tgt, reqCodec, outFps, ecvSize, True)
                End If
            End If

            If (emguCV_VW IsNot Nothing) Then
                If (emguCV_VW.IsOpened() = True) Then
                    actBe = emguCV_VW.Get(CAP_PROP_BACKEND)
                    If (actBe = CAP_FFMPEG) Then
                        WriteLog(" - Output file opened with backend : " & actBe & " FFMPEG ")
                    ElseIf (actBe = CAP_MSMF) Then
                        WriteLog(" - Output file opened with backend : " & actBe & " MSMF ")
                    ElseIf (actBe = CAP_DSHOW) Then
                        WriteLog(" - Output file opened with backend : " & actBe & " DSHOW ")
                    ElseIf (actBe = CAP_GSTREAMER) Then
                        WriteLog(" - Output file opened with backend : " & actBe & " GSTREAMER ")
                    Else
                        WriteLog(" - Output file opened with backend : " & actBe)
                    End If
                End If
            End If
        Catch ex As Exception
            Dim exStr As String = ex.ToString()
            Dim endSub As Integer = Math.Max(exStr.ToUpper().IndexOf(vbCrLf & "   AT "), 0)
            WriteLog(" - An exception was raised opening the output file. ")
            WriteLog(" - " & exStr.Substring(0, endSub) & vbCrLf)
            WriteLog(" --- The chosen combination of Output Container and CODEC are not supported by the Backend. " & vbCrLf)
            If File.Exists(tgt) Then
                File.Delete(tgt)   '  Delete any junk left over by the creation of the file.
            End If
        End Try
        Return emguCV_VW
    End Function

    Public Sub CompressBaslerFile(ByVal src As String,
                                  ByVal tgtDir As String,
                                  ByVal outFps As UInt16,
                                  ByVal codecSel As String,
                                  minFramePC As UInt16,
                                  maxFramePC As UInt16)

        Dim iVWOutputQuality As Double = 1
        Dim iVWParallelEncodingStripes As Double = -1
        Dim rc As Boolean = True

        Dim tPrev As UInt32 = 0
        Dim bytes(8) As Byte
        Dim t_init As UInt32
        Dim t_end As UInt32
        Dim t As UInt32         'timestamp of frame - 04 bytes
        Dim Padx As UInt64      'any padding        - 08 bytes
        Dim nPixType As UInt64  'Pixel Type         - 08 bytes
        Dim Width As UInt32     'frame width        - 04 bytes
        Dim Height As UInt32    'frame height       - 04 bytes
        Dim Buf As UInt32       'more padding       - 04 bytes
        '                       'Total              - 32 bytes
        Dim frameLength As UInt32             'framelength        - 04 bytes
        Dim fps As UInt16 = 30

        Dim tgt_h264 As String
        Dim tgt_mp4 As String
        Dim tgt_json As String

        Dim cmd As String
        Dim timeout As Integer

        Dim camera As String
        camera = src.Substring(src.IndexOf("Basler") + 6, 1)

        Dim srcFI As System.IO.FileInfo
        srcFI = My.Computer.FileSystem.GetFileInfo(src)
        Dim reqCodec As Int32
        Dim reqBackend As Integer

        '// Select Codec -  High compression rate lossy image quality
        reqCodec = OpenCvSharp.VideoWriter.FourCC(codecSel.Substring(0, 1),
                                               codecSel.Substring(1, 1),
                                               codecSel.Substring(2, 1),
                                               codecSel.Substring(3, 1))

        tgt_h264 = src.Replace(".bin", "_H264.mp4")

        If File.Exists(tgt_h264) Then
            WriteLog(" --- Skipping '" & tgt_h264 & "' as output file already exists.")
        Else
            Dim inputFile = IO.File.Open(src, IO.FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
            If src.ToUpper.Contains("GTTR2") Then
                'time_div = 1000000 for runid < 456
                time_div = 1000000
                Dim runid As UInt16
                runid = src.Substring(src.Length - 9, 5)
                If runid > 455 Then
                    time_div = 1000
                End If
            Else
                time_div = 100
            End If
            numFileFrames = 0
            Dim numSkipFrames As UInt32 = 0
            Dim numMaxFrames As UInt32 = mBHFrames
            If minFramePC > 0 Then
                numSkipFrames = ((minFramePC * mBHFrames) \ 100)
                inputFile.Seek(numSkipFrames * mBHFramelength, 0)
            End If
            If maxFramePC < 100 Then
                numMaxFrames = ((maxFramePC * mBHFrames) \ 100)
            End If

            Dim emguCV_VW As Emgu.CV.VideoWriter

            WriteLog(" - Converting " & src & vbCrLf & "                                 to " & tgt_h264)

            Try
                '// Loop through the frames
                While ((inputFile.Read(bytes, 0, 4) > 0) And ((numFileFrames + numSkipFrames) < numMaxFrames))
                    t = BitConverter.ToUInt32(bytes, 0)         'timestamp of frame - 04 bytes

                    inputFile.Read(bytes, 0, 8)
                    Padx = BitConverter.ToUInt64(bytes, 0)      'any padding        - 08 bytes

                    inputFile.Read(bytes, 0, 8)
                    nPixType = BitConverter.ToUInt64(bytes, 0)  'Pixel Type         - 08 bytes

                    inputFile.Read(bytes, 0, 4)
                    Width = BitConverter.ToUInt32(bytes, 0)     'frame width        - 04 bytes

                    inputFile.Read(bytes, 0, 4)
                    Height = BitConverter.ToUInt32(bytes, 0)    'frame height       - 04 bytes

                    inputFile.Read(bytes, 0, 4)
                    Buf = BitConverter.ToUInt32(bytes, 0)       'more padding       - 04 bytes

                    '                                           'Total              - 32 bytes

                    Dim cvsSize As New OpenCvSharp.Size(Width, Height)
                    Dim ecvSize As New Drawing.Size(Width, Height)
                    frameLength = Width * Height
                    Dim framebytes = New Byte(frameLength - 1) {}
                    inputFile.Read(framebytes, 0, frameLength)

                    If (frameLength > 0) Then
                        Dim ImageAsMat As New OpenCvSharp.Mat(Height, Width, OpenCvSharp.MatType.CV_8U)

                        If ((nPixType = PixelType_BayerBG8) Or (nPixType = PixelType_BayerRG8)) Then
                            ImageAsMat = GetMatFromColorImage(framebytes,
                                                              Width,
                                                              Height,
                                                              PixelFormat.Format8bppIndexed,
                                                              nPixType)
                        Else   ' nPixType = PixelType_Mono8
                            ImageAsMat = GetMatFromMonoImage(framebytes, Height, Width)
                        End If

                        ''''''''''''''''' open the output stream if it isn't open '''''''''''''''''''
                        reqBackend = CAP_ANY


                        If (emguCV_VW Is Nothing) Then
                            ''''' operator selected EmguOpenCV ''''''''''''''''''''''
                            t_init = t
                            t_end = (mBHInitTimestamp + ((maxFramePC / 100) * (mBHEndTimestamp - mBHInitTimestamp)))
                            emguCV_VW = OpenEmguCVWriter(tgt_h264,
                                                         reqBackend,
                                                         reqCodec,
                                                         outFps,
                                                         ecvSize,
                                                         iVWOutputQuality,
                                                         iVWParallelEncodingStripes)

                            '''''''''''''   log the state of the opened output file    '''''''''''''''''''''
                            If (emguCV_VW IsNot Nothing) Then
                                WriteLog(" - VideoWriter opened output file." & tgt_h264)
                            Else
                                WriteLog(" --- VideoWriter could not open output file." & tgt_h264)
                                inputFile.Close()

                                If emguCV_VW IsNot Nothing Then
                                    emguCV_VW.Dispose()
                                End If
                                Exit Sub
                            End If
                        End If

                        ''''''''''''''''''''''''''''' write the current frame to the output file ''''''''''''''
                        If emguCV_VW IsNot Nothing Then
                            Dim emguCV_VWMat As Emgu.CV.Mat = New Emgu.CV.Mat(ImageAsMat.Height,
                                                                              ImageAsMat.Width,
                                                                              ImageAsMat.Depth,
                                                                              ImageAsMat.Channels,
                                                                              ImageAsMat.Data,
                                                                              (ImageAsMat.Width * ImageAsMat.Channels))
                            emguCV_VW.Write(emguCV_VWMat)
                        End If
                        ImageAsMat.Dispose()

                    End If
                    numFileFrames += 1

                    gctm = GC.GetTotalMemory(True)

                    If (numFileFrames Mod 1000) < 1 Then
                        WriteLog(" - frames processed " & numFileFrames & ".")
                    End If
                End While

                '''''''''''''   Done processing the input file, close out the objects   ''''''''''''''''''''''''''''''
                inputFile.Close()

                If emguCV_VW IsNot Nothing Then
                    emguCV_VW.Dispose()
                End If

                WriteLog(" - File timestamps  ( Init " & t_init & " Final " & t &
                                  " Elapsed " & ((t - t_init) / time_div) & " seconds )")
                WriteLog(" - Processed " & numFileFrames & " input frames.")

                totalFrames += numFileFrames

            Catch ex As Exception
                inputFile.Close()

                If emguCV_VW IsNot Nothing Then
                    emguCV_VW.Dispose()
                End If
                WriteLog(" --- Exception raised  " & vbCrLf & ex.ToString)
                WriteLog(" --- Failed processing input file  " & src)
            End Try

        End If

        '''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''
        '
        'ffmpeg.exe -i BaslerOut_001_00005_H264.mp4 -c:v libx265 -c:a copy output.mp4
        '
        tgt_mp4 = src.Replace(".bin", ".mp4")
        If File.Exists(tgt_mp4) Then
            WriteLog(" --- Skipping '" & tgt_mp4 & "' as output file already exists.")
        Else
            cmd = " /C .\\ffmpeg.exe -i " & tgt_h264 & " -c:v libx265 -preset ultrafast -crf 0 -x265-params ""keyint=20:min-keyint=20"" " & tgt_mp4 & " "
            '.\\ffmpeg.exe -i \\tri-esgauto\GTTR2CPU\00001\Video\Basler1Out_001_00456_H264.mp4 -c:v libx265 -preset ultrafast -crf 0 -x265-params "keyint=20:min-keyint=20" -c: a copy \\ tri - esgauto \ GTTR2CPU \ 1 \ Video \ Basler1Out_001_00456.mp4

            timeout = (6 * 60 * 60 * 1000) '6 hours in milliseconds

            rc = ShellWWait("cmd", cmd, timeout)

        End If

        '''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''
        ' Set the status on the catalog entry for the mp4 file to 15
        UpsertCatalogStatus(rc, 15, src, camera, tgt_mp4)

        ''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''

        '''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''
        '
        'ffprobe -show_packets -of json  tgt_mp4 >output.json
        '
        tgt_json = tgt_mp4.Replace(".mp4", ".json")
        cmd = " /C .\\ffprobe.exe -i " & tgt_mp4 & " -show_packets -of json  >" & tgt_json

        timeout = (1 * 60 * 60 * 1000) '1 hour in milliseconds

        rc = ShellWWait("cmd", cmd, timeout)
        '''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''

        If File.Exists(tgt_json) Then
            ' Process the json files to create the index entries for this file.
            '''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''
            '
            'ReadFFProbeJson tgt_json -flags
            '
            cmd = " /C .\ReadFFProbeJson\ReadFFProbeJson.exe " & dbSvr & " " & dbName & " " & tgt_json & " " & time_div & " >output.txt"

            timeout = (1 * 60 * 60 * 1000) '1 hour in milliseconds

            rc = ShellWWait("cmd", cmd, timeout)
        End If

        ''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''
        ' Completed, set the status to 5
        UpsertCatalogStatus(rc, 5, src, camera, tgt_mp4)
        ''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''''

    End Sub
    Public Sub UpsertCatalogStatus(ByRef rc As Boolean, ByRef Status As Integer, ByRef src As String, ByRef camera As String, ByRef tgt As String)
        Dim cat_recordid As String = "0"

        Select Case camera
            Case "1"
                cat_recordid = "16"
            Case "2"
                cat_recordid = "17"
            Case "3"
                cat_recordid = "18"
            Case "4"
                cat_recordid = "24"
            Case "5"
                cat_recordid = "25"
            Case "6"
                cat_recordid = "26"
            Case "7"
                cat_recordid = "27"
            Case "8"
                cat_recordid = "28"
        End Select

        Dim updSql As String = "UPDATE [dbo].[Catalog] SET [Status] = "

        Dim insSql As String = "INSERT INTO [dbo].[Catalog] ([Time],[TestId],[RecordId],[Vehicle],[RunId],[Valid],[Count],[Name],[Status]) "
        insSql &= "SELECT [Time],[TestId],(" & cat_recordid & "),[Vehicle],[RunId],[Valid],[Count],"
        insSql &= " '" & tgt & "' "

        If Not rc Then
            'Something went wrong with the ffmpeg compression process; we waited longer than an hour
            ' Write the catalog record with an error status
            updSql &= " -5 "

            insSql &= "," & -5 & " "

        Else
            ' Write the catalog record with a success status
            updSql &= " " & Status & " "

            insSql &= ", " & Status & " "
        End If

        updSql &= "WHERE [Name] LIKE '" & tgt & "' "

        insSql &= "FROM [dbo].[Catalog] where Name like '" & src & "'"

        Dim rows As Integer

        Try    ' to upsert the row
            rows = pubDB.ExecuteSQL(updSql)
            If rows < 1 Then
                rows = pubDB.ExecuteSQL(insSql)
            End If
        Catch ex As Exception
            Console.WriteLine("---  An exception occurred attempting to upsert row to table.  ---")
            Console.WriteLine(ex.ToString().Substring(0, 79))
            If ex.ToString().Contains("A transport-level error has occurred") Then
                pubDB.CloseDatabaseConnection()
                pubDB.OpenDatabaseConnection()
                rows = pubDB.ExecuteSQL(updSql)
                If rows < 1 Then
                    rows = pubDB.ExecuteSQL(insSql)
                End If
            Else
                Console.WriteLine("---  Attempting to continue  ---")
                Console.WriteLine(DateTime.Now.ToString("yyyy/MM/dd HH:mm:ss"))
            End If
        End Try
    End Sub

    Public Function ShellWWait(ByVal ProcessPath As String, ByVal ArgString As String, ByVal timeout As Integer) As Boolean
        Dim rc As Boolean = True
        Dim objProcess As System.Diagnostics.Process
        Try
            objProcess = New System.Diagnostics.Process()
            objProcess.StartInfo.FileName = ProcessPath
            objProcess.StartInfo.WindowStyle = ProcessWindowStyle.Normal

            WriteLog(" - Exec cmd > " & ArgString)

            Dim info As ProcessStartInfo = New ProcessStartInfo(ProcessPath)
            info.Arguments = ArgString
            info.WindowStyle = 1 ' Hidden
            'info.WindowStyle = 0 ' Shown
            info.ErrorDialog = True
            'info.UseShellExecute = False
            objProcess = Process.Start(info)

            'Wait until the process passes back an exit code 
            If Not objProcess.WaitForExit(timeout) Then
                rc = False
            End If

            'Free resources associated with this process
            objProcess.Close()
        Catch ex As Exception
            rc = False
            WriteLog("Could not start process " & ProcessPath & "Error")
        End Try
        Return rc
    End Function
    Public Sub GetBaslerHeader(ByVal srcFile As String)
        Dim bytes(8) As Byte
        Dim t As UInt32         'timestamp of frame - 04 bytes
        Dim Padx As UInt64      'any padding        - 08 bytes
        Dim nPixType As UInt64  'Pixel Type         - 08 bytes
        'Dim Width As UInt32    'frame width        - 04 bytes
        'Dim Height As UInt32   'frame height       - 04 bytes
        'Dim Buf As UInt32      'more padding       - 04 bytes
        '                       'Total              - 32 bytes
        'Dim frameLength As UInt32             'framelength        - 04 bytes

        Dim srcFI As System.IO.FileInfo
        srcFI = My.Computer.FileSystem.GetFileInfo(srcFile)
        mBHFilesize = srcFI.Length

        Dim inputFile = IO.File.Open(srcFile, IO.FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
        inputFile.Read(bytes, 0, 4)         'timestamp of frame - 04 bytes
        t = BitConverter.ToUInt64(bytes, 0)
        mBHInitTimestamp = t

        inputFile.Read(bytes, 0, 8)
        Padx = BitConverter.ToUInt64(bytes, 0)      'any padding        - 08 bytes

        inputFile.Read(bytes, 0, 8)
        nPixType = BitConverter.ToUInt64(bytes, 0)  'Pixel Type         - 08 bytes
        mBHPixType = "0x0" & nPixType.ToString("X")

        inputFile.Read(bytes, 0, 4)
        mBHWidth = BitConverter.ToUInt32(bytes, 0)     'frame width        - 04 bytes

        inputFile.Read(bytes, 0, 4)
        mBHHeight = BitConverter.ToUInt32(bytes, 0)    'frame height       - 04 bytes

        mBHFramelength = Padx
        mBHFramelength += 32
        '        mBHFramelength = (32 + (mBHWidth * mBHHeight))

        mBHFrames = (mBHFilesize / mBHFramelength)

        inputFile.Seek(-1 * mBHFramelength, 2)
        inputFile.Read(bytes, 0, 4)         'timestamp of frame - 04 bytes
        t = BitConverter.ToUInt64(bytes, 0)
        mBHEndTimestamp = t

        inputFile.Close()
    End Sub
    Public Sub WriteLog(ByVal msg As String)
        Console.WriteLine(Now.ToLocalTime & msg)
    End Sub
    Sub Main(args As String())
        Dim src As String = ""
        Dim startTime As Date = Now
        Dim endTime As Date = startTime
        Dim elapsedTime As TimeSpan

        mode = 2

        dbSvr = args(0)
        dbName = args(1)

        Dim newDB As New DbConn(dbSvr, dbName)
        pubDB = newDB

        ' Build list of files to process.
        Dim catSQL = "Select Replace([Name], 'Main\Index', 'Video\') as Name"
        catSQL &= "     From [dbo].[Catalog]"
        catSQL &= "    Where name Like '%Main\IndexBasler%bin'"
        catSQL &= "      And REPLACE([Name], 'Main\Index', 'Video\') NOT in"
        catSQL &= "       (Select REPLACE([Name],'.mp4', '.bin') as Name "
        catSQL &= "          From [dbo].[Catalog]"
        catSQL &= "         Where [Name] Like '%Basler%mp4'"
        catSQL &= "           And status = 5)"
        catSQL &= " order by vehicle, runid, name"

        Dim DT As DataTable = pubDB.GetDataTable(catSQL)

        For Each r As DataRow In DT.Rows
            src = r("Name").ToString

            numFileFrames = 0
            totalFrames = 0
            If WhatIsThisThing(src) = FileSystemObject.Directory Then
                Console.WriteLine(Now.ToLocalTime & " - Found directory " & src)
                RecursiveFileProcessor.ProcessDirectory(src, src, 30, "X264", 0, 100)
            ElseIf WhatIsThisThing(src) = FileSystemObject.File Then
                Console.WriteLine(Now.ToLocalTime & " - Found file " & src)
                RecursiveFileProcessor.ProcessFile(src, src.Substring(0, src.Length - 4), 30, "avc1", 0, 100)
                'RecursiveFileProcessor.ProcessFile(src, src.Substring(0, src.Length - 4), 30, "H264", 0, 100)
            Else
                Console.WriteLine(Now.ToLocalTime & " --- A valid input file must be provided. " & src)
            End If

            Console.WriteLine(Now.ToLocalTime & " - Exiting file conversion, frames processed : " & totalFrames)
            endTime = Now
            elapsedTime = endTime - startTime
            Console.WriteLine("Start Time : (" & startTime.ToString() & ") End Time : (" & endTime.ToString() & ") Elapsed Time : (" & elapsedTime.ToString & ")")
        Next
    End Sub
End Module
