{ PartLoader inside Altium. Everything else happens in PartLoader.exe, so keep this file small.

  PartLoader.exe copies it to its "altium" folder and fills in the names between @@.
  An error that is not caught here stops Altium in its script debugger, hence the try blocks. }

{ Adds the user's library to Installed Libraries. PartLoader.exe writes the list of files, one per line. }
procedure AddLibraries;
var
  Files: TStringList;
  Known: TStringList;
  I: Integer;
begin
  Files := TStringList.Create;
  Known := TStringList.Create;
  try
    try
      if not FileExists('@@LIBRARIES@@') then Exit;
      Files.LoadFromFile('@@LIBRARIES@@');
      for I := 0 to IntegratedLibraryManager.InstalledLibraryCount - 1 do
        Known.Add(IntegratedLibraryManager.InstalledLibraryPath(I));
      for I := 0 to Files.Count - 1 do
        if Known.IndexOf(Files[I]) < 0 then
          if FileExists(Files[I]) then IntegratedLibraryManager.InstallLibrary(Files[I]);
      { Tells PartLoader.exe that this list is done. }
      Files.SaveToFile('@@ADDED@@');
    except
      { Placing and opening work without it, and it is tried again next time. }
    end;
  finally
    Known.Free;
    Files.Free;
  end;
end;

{ Run by the button in Altium's menus. }
procedure OpenPartLoader;
begin
  AddLibraries;
  try
    RunApplication('"@@APP@@"');
  except
    ShowMessage('Không mở được PartLoader: @@APP@@');
  end;
end;

{ Run by PartLoader.exe. The job file names the symbol on line 1 and its library on line 2. }
procedure PlacePart;
var
  Job: TStringList;
  Sheet: ISch_Document;
  IsSheet: Boolean;
begin
  AddLibraries;
  Job := TStringList.Create;
  try
    try
      if not FileExists('@@JOB@@') then Exit;
      Job.LoadFromFile('@@JOB@@');
      DeleteFile('@@JOB@@');
      if Job.Count < 2 then Exit;

      { Altium gives no sheet when another kind of document is in front, and the library when that is a SchLib. }
      Sheet := nil;
      if SchServer <> nil then Sheet := SchServer.GetCurrentSchDocument;
      IsSheet := False;
      if Sheet <> nil then IsSheet := Sheet.ObjectId = eSheet;
      if not IsSheet then
      begin
        ShowMessage('Hãy mở hoặc chuyển sang một bản vẽ schematic (.SchDoc) rồi đặt lại linh kiện.');
        Exit;
      end;

      { The part follows the mouse until it is clicked into place; Space turns it, Esc ends. }
      ResetParameters;
      AddStringParameter('LibReference', Job[0]);
      AddStringParameter('Library', Job[1]);
      RunProcess('IntegratedLibrary:PlaceLibraryComponent');
    except
      ShowMessage('Altium không đặt được linh kiện này. Hãy thử mở thư viện của nó bằng nút Mở thư mục trong PartLoader.');
    end;
  finally
    Job.Free;
  end;
end;
