{ PartLoader inside Altium. Everything else happens in PartLoader.exe, so keep this file small.

  PartLoader.exe copies it to its "altium" folder and fills in the two names between @@.
  An error that is not caught here stops Altium in its script debugger, hence the try blocks. }

{ Run by the button in Altium's menus. }
procedure OpenPartLoader;
begin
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
