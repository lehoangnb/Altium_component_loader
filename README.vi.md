# PartLoader

[English](README.md) · **Tiếng Việt**

Lấy symbol, footprint và mô hình 3D từ **SamacSys (Component Search Engine)**, **EasyEDA (LCSC)** và **SnapEDA**, rồi đặt thẳng vào schematic của Altium Designer.

- Tìm trên ba nguồn trong một cửa sổ. SamacSys và EasyEDA: xem trước rồi đặt bằng một nút; SnapEDA: tải ngay trong app, PartLoader tự đặt.
- Gom mọi linh kiện vào một cặp `SchLib` + `PcbLib` và tự thêm vào **Installed Libraries**.
- Nhận file tải về (`.zip`, `.IntLib`, `.SchLib`, `.PcbLib`, `.epw`) và nhập thư viện của loader cũ.
- Mở từ nút **PartLoader** ngay trong Altium.
- Giao diện tiếng Anh (mặc định) và tiếng Việt.

**Mục lục**: [Lấy bộ cài](#lấy-bộ-cài) · [Cài đặt](#cài-đặt) · [Sử dụng](#sử-dụng) · [Thiết lập và tài khoản](#thiết-lập-và-tài-khoản) · [Dành cho người bảo trì](#dành-cho-người-bảo-trì)

> **Ngôn ngữ**: PartLoader mở bằng tiếng Anh. Đổi sang tiếng Việt ở ô **Language / Ngôn ngữ** trên cùng của bộ cài hoặc của **Settings** (Cài đặt). Tên nút trong tài liệu này là tên trong giao diện tiếng Việt.

## Lấy bộ cài

Tải `PartLoader-Setup-<phiên bản>.exe` ở trang [Releases](https://github.com/lehoangnb/Altium_component_loader/releases/latest). Bản `.zip` ở cùng trang dành cho người không muốn dùng bộ cài.

Bộ cài chưa có chữ ký số, nên Windows SmartScreen có thể cảnh báo khi chạy. Chỉ chạy file tải từ trang trên.

**Tự tạo bộ cài** từ mã nguồn: cần Windows, Git và .NET SDK 9.0.200 trở lên; chạy trong PowerShell:

```powershell
git clone https://github.com/lehoangnb/Altium_component_loader.git
cd Altium_component_loader
.\build.ps1
```

Bộ cài `PartLoader-Setup-<phiên bản>.exe` và bản `.zip` nằm trong thư mục `dist`.

## Cài đặt

1. Lưu việc đang làm, đóng Altium, rồi chạy `PartLoader-Setup-<phiên bản>.exe`. Không cần quyền quản trị.
2. Chọn ngôn ngữ, nơi cài chương trình và **thư mục chứa thư viện linh kiện**. Cả hai đường dẫn phải là đường dẫn không dấu, ví dụ `D:\PartLoader`.
3. Mở PartLoader, vào **Cài đặt**, nhập tài khoản SamacSys (nếu dùng nguồn này). Từ lần mở Altium sau, nút **PartLoader** nằm cạnh menu Help và trong menu Tools.

Nếu thư mục đã có thư viện, bộ cài giữ nguyên và PartLoader dùng tiếp thư viện đó. Nếu chưa có, bộ cài tạo một thư viện trống để Altium thấy ngay từ lần mở sau. Khi chọn thư mục khác, thư viện cũ vẫn ở chỗ cũ, không được chuyển sang. Để cập nhật, chạy bộ cài mới; các ô đã điền sẵn lựa chọn lần trước. Bản 1.5.1 trở về trước chỉ có tiếng Việt, nên sau khi cập nhật từ các bản đó hãy chọn lại ngôn ngữ nếu muốn dùng tiếng Việt.

Để gỡ, dùng danh sách ứng dụng trong Settings của Windows. Thư viện và thiết lập được giữ lại.

**Không dùng bộ cài**: giải nén `PartLoader-<phiên bản>.zip`, chạy `PartLoader.exe`, đóng Altium rồi bấm **Thêm nút** trong Cài đặt. Nếu chuyển thư mục sang chỗ khác, hãy bấm **Thêm nút** lại. Để gỡ, bấm **Gỡ nút** rồi xóa thư mục.

Cần Windows 10 trở lên 64-bit (đã có sẵn .NET Framework 4.8). Trang SnapEDA trong app dùng WebView2, có sẵn trong Windows 11 và phần lớn máy Windows 10; nếu máy thiếu, PartLoader mở trình duyệt thường và tự nhận file từ thư mục Downloads.

## Sử dụng

| Việc | Cách làm |
|---|---|
| Lấy từ SamacSys | Nhập mã, Enter, chọn linh kiện, bấm **Đặt vào schematic** |
| Lấy từ EasyEDA | Nhập mã hãng hoặc mã LCSC (`C7593`), chọn nguồn **EasyEDA** bên cạnh ô tìm, Enter, chọn linh kiện, bấm **Đặt vào schematic**. Không cần tài khoản |
| Lấy từ SnapEDA | Nhập mã, chọn nguồn **SnapEDA**, Enter, chọn linh kiện và bấm tải định dạng **Altium** ngay trong tab **Kết quả tìm kiếm**. PartLoader tự đưa vào thư viện và đặt vào schematic (bỏ chọn ở đầu trang nếu chỉ muốn lưu) |
| Dùng file đã tải | **Mở file tải về…** hoặc kéo thả `.zip`, `.IntLib`, `.SchLib`, `.PcbLib`, `.epw` vào cửa sổ |
| Đặt lại linh kiện cũ | Tab **Thư viện của tôi**, bấm đúp vào linh kiện |
| Xóa linh kiện | Tab **Thư viện của tôi**, chọn một hoặc nhiều dòng (Ctrl, Shift, Ctrl+A), bấm **Xóa…** hoặc phím Delete |
| Nhập từ loader cũ | Tab **Thư viện của tôi**, bấm **Nhập thư viện cũ…**, đánh dấu linh kiện cần lấy, bấm **Nhập** |

Nguồn mặc định mỗi lần mở là SamacSys. Khi SamacSys không có linh kiện hoặc chưa có symbol, PartLoader tự tìm đúng mã đó trên EasyEDA; EasyEDA cũng không có thì mở trang SnapEDA.

Khi đặt, linh kiện bám theo chuột: bấm để thả, Space để xoay, Esc để kết thúc.

SnapEDA chỉ cần đăng nhập một lần; PartLoader không đọc mật khẩu này. Điều khoản của SnapEDA (mục 5.1 j) cấm phần mềm tự tìm và tự tải khi chưa được họ cho phép, vì vậy bước chọn linh kiện và bấm tải là của bạn.

### Linh kiện từ EasyEDA

- **Bản quyền**: symbol, footprint và mô hình 3D lấy từ **JLCEDA/EasyEDA Official Library** (<https://lceda.cn/>, <https://easyeda.com>), bản quyền thuộc JLCEDA/EasyEDA. Thông báo đi kèm dữ liệu chỉ nêu rõ quyền dùng trong thiết kế thương mại *khi dùng trong JLCEDA/EasyEDA*. Hãy hỏi họ trước khi dùng cho sản phẩm thương mại thiết kế bằng Altium. Nguồn và nguyên văn thông báo nằm trong tham số `Library Source` và `Library License` của symbol; đừng xóa.
- **Giới hạn**: máy chủ tạm từ chối vài phút khi nhận khoảng chục yêu cầu liên tiếp. PartLoader chỉ tải linh kiện đang chọn và không tự thử lại. Điều khoản của EasyEDA cấm tải tự động hàng loạt.
- **Kiểm tra lại sau khi lấy**: PartLoader vẽ lại linh kiện từ dữ liệu của EasyEDA và báo ở thanh trạng thái khi có phần phải thay thế, như pad hình lạ hay linh kiện nhiều phần. Lớp kem hàn theo luật của Altium, cộng thêm các vùng kem hàn vẽ riêng trong EasyEDA.

### Thư viện chung

Mọi linh kiện nằm trong một cặp file ở thư mục thư viện (mặc định `Documents\PartLoader`):

- `PartLoader.SchLib` và `PartLoader.PcbLib`: thư viện để dùng trong Altium. PartLoader tự thêm cả hai vào **Installed Libraries**.
- `PartLoader.json`: hãng, mô tả và nguồn của từng linh kiện. Mất file này thì thư viện vẫn dùng được.
- `.bak`: bản ngay trước lần thêm hoặc xóa gần nhất.

Việc thêm vào **Installed Libraries** diễn ra khi cài đặt và khi mở PartLoader, dù Altium đang mở hay đóng. File thư viện nào chưa có thì PartLoader tạo sẵn file trống, nên thư viện hiện trong Altium cả khi chưa có linh kiện. Nếu bạn gỡ thư viện khỏi danh sách đó, PartLoader sẽ thêm lại; muốn tự quản lý thì bỏ chọn **Tự thêm thư viện linh kiện vào Installed Libraries của Altium** trong Cài đặt. Khi đổi thư mục thư viện hoặc gỡ PartLoader, thư viện cũ vẫn nằm trong danh sách vì bản vẽ cũ có thể còn dùng.

PartLoader không đụng tới linh kiện nào ngoài linh kiện đang được thêm hay xóa, nên bạn có thể sửa thư viện trong Altium. Khi tải một mã đã có nhưng nội dung khác, PartLoader hỏi bạn dùng bản cũ hay thêm thành `<mã>_2`. Các linh kiện có footprint giống hệt nhau dùng chung một footprint.

Nếu đang sửa thư viện trong Altium, hãy **lưu trước khi thêm hoặc xóa linh kiện**. Altium tự nạp lại thư viện khi file thay đổi; nếu lưu đè bản đang sửa dở sau đó, linh kiện vừa thêm sẽ mất và linh kiện vừa xóa sẽ trở lại.

**Xóa** bỏ symbol, cùng footprint và mô hình 3D mà không linh kiện nào khác dùng. Linh kiện đã đặt trên schematic và PCB vẫn còn, nhưng không cập nhật từ thư viện được nữa. Khi xóa linh kiện cuối cùng, thư viện trống vẫn còn để Altium không báo thiếu file.

### Nhập từ loader cũ

PartLoader tự tìm thư viện của **SamacSys Altium Library Loader** (`SamacSys.SchLib`) và **SnapEDA Altium Plugin** qua nút của chúng trong menu Altium và các thư mục cài mặc định. Thư viện ở chỗ khác thì bấm **Chọn thư mục…**; các thư mục con cũng được đọc, trừ `History`, `Temp`, `Backup…`.

- Thư viện cũ chỉ được đọc, không bị sửa.
- Linh kiện trùng tên với linh kiện đã có hiện màu xám và không được đánh dấu sẵn. Nếu vẫn chọn, nó được thêm thành `<mã>_2`. Khi nhiều file cũ có cùng một mã, bản trong file mới nhất được đánh dấu.
- Symbol dùng footprint nằm ở một thư viện khác vẫn giữ nguyên liên kết tới thư viện đó.
- Bản vẽ cũ vẫn trỏ tới thư viện cũ, vì vậy đừng xóa thư viện cũ khi còn dùng các bản vẽ đó.

Bản 1.0 lưu mỗi linh kiện một thư mục. Lần chạy đầu tiên, bản 1.1 chép các linh kiện đó vào thư viện chung và giữ nguyên thư mục cũ, vì schematic cũ có thể còn trỏ tới.

## Thiết lập và tài khoản

- Thiết lập nằm ở `%APPDATA%\PartLoader\settings.json`. Mật khẩu SamacSys được mã hóa theo tài khoản Windows, nên chép file sang máy hay tài khoản khác thì phải nhập lại mật khẩu.
- Ngôn ngữ: đổi ở ô **Language / Ngôn ngữ** trong **Cài đặt**; cửa sổ mở lại ngay bằng ngôn ngữ mới. Thông báo hiện trong Altium cũng theo ngôn ngữ này.
- Proxy: PartLoader dùng thiết lập của Windows. Muốn dùng proxy riêng thì nhập dạng `máy:cổng` trong **Cài đặt**.
- Symbol SamacSys được vẽ theo kiểu Altium (khung vàng); có thể tắt trong **Cài đặt**.

## Dành cho người bảo trì

```powershell
.\build.ps1
```

Lệnh trên chạy kiểm thử rồi tạo `dist\PartLoader`, file zip và bộ cài `dist\PartLoader-Setup-<phiên bản>.exe`. Cần .NET SDK 9.0.200 trở lên. Phiên bản khai báo ở một chỗ duy nhất: `Directory.Build.props`.

```
src/PartLoader.Core      toàn bộ xử lý, không có giao diện
  Texts.cs               ngôn ngữ của giao diện và thông báo
  Design.cs              mô hình trung gian: Symbol, Footprint
  Altium/                đọc và ghi SchLib, PcbLib, IntLib (không cần Altium)
  Sources/               SamacSys, EasyEDA, SnapEDA, file tải về, thư viện của loader cũ
  PartStore.cs           thư viện chung trên đĩa
  Installation.cs        cài và gỡ chương trình
  Bridge/                nút trong menu Altium và lệnh đặt linh kiện
src/PartLoader.App       giao diện WinForms
src/PartLoader.Setup     bộ cài: một file exe chứa sẵn chương trình
altium/                  script chạy trong Altium: mở app, đặt linh kiện
tests/PartLoader.Tests   kiểm thử, không cần mạng hay Altium
```

Luồng dữ liệu: nguồn → `PartFiles` (SchLib + PcbLib) → `PartStore` → `AltiumBridge`.

- **Chữ hiện cho người dùng**: viết cả hai ngôn ngữ ngay tại chỗ, `T("English", "Tiếng Việt")`. Không dùng `const` hay `static readonly` cho các chuỗi này, vì ngôn ngữ có thể đổi khi đang chạy. Script Altium nhận chữ qua các dấu `@@…@@`.
- **Tài liệu**: `README.md` và `README.vi.md` có cùng nội dung; sửa cả hai.
- **Thêm nguồn mới**: viết một lớp trong `Sources/` trả về `PartFiles`, rồi gọi `store.Save` từ `MainForm`. Nguồn chỉ có dữ liệu vẽ thì dựng `Symbol` và `Footprint`, sau đó dùng `SchLib.Write` và `PcbLib.Write`.
- **SamacSys thêm lệnh vẽ mới**: thanh trạng thái báo "Bỏ qua lệnh vẽ chưa hỗ trợ". Thêm một `case` trong `SamacSysDrawing.Run`.
- **EasyEDA thêm hình mới**: thanh trạng thái báo "Bỏ qua hình chưa hỗ trợ". Thêm một `case` trong `EasyEdaDrawing`. Đơn vị là 10 mil, trục Y hướng xuống. Vị trí 3D tính từ đường bao vẽ trên footprint và lưới OBJ, vì EasyEDA không cho biết gốc của mô hình. Định dạng này không có tài liệu chính thức; cách gọi máy chủ được tham khảo từ [EasyEDALoader](https://github.com/expired6978/EasyEDALoader) (GPL-3.0), không dùng lại mã nguồn của họ.
- **Gộp thư viện** (`SchLib.Merge`, `PcbLib.Merge`): chép nguyên phần lưu của từng linh kiện, chỉ sửa danh sách ở đầu file, tên và liên kết. Không đọc ra rồi vẽ lại, vì sẽ mất những gì người dùng đã thêm trong Altium.
- **Xóa khỏi thư viện** (`SchLib.Remove`, `PcbLib.Remove`): mô hình 3D được gọi theo số thứ tự, nên phải đánh số lại các mô hình còn lại sau khi xóa.
- **Trang SnapEDA** (`SnapEdaView.cs`): chỉ là trình duyệt và chỗ nhận file. Không thêm code tự bấm hay đọc trang; muốn tự động hoàn toàn thì phải xin API chính thức tại <https://www.snapeda.com/get-api/>.
- **Altium đọc footprint báo lỗi**: Altium từ chối cả footprint nếu một byte lệch chỗ. Các khối mặc định trong `PcbLib.cs` lấy từ file do Altium 26 lưu; so sánh lại với file mới khi cần.
- **Altium vẽ khối hộp xám thay cho mô hình 3D**: thân linh kiện không tìm được mô hình của nó. `MODEL.CHECKSUM` trong thân là số không dấu, còn `CHECKSUM` trong danh sách mô hình là số có dấu. Đường bao và độ cao của thân lấy từ chính file STEP (`StepSize.cs`). Khi mở app, `PartStore.Repair` sửa các thân do bản 1.3.0 trở về trước ghi; thân đã được Altium lưu lại thì để nguyên.
- **Script `altium/PartLoader.pas`**: giữ thật nhỏ. Lỗi không được bắt sẽ làm Altium dừng trong trình gỡ lỗi. Các dấu `@@…@@` được thay khi PartLoader ghi script ra.
- **Menu**: Altium ghi đè `DXP.RCS` khi đóng, nên chỉ sửa được lúc Altium đã tắt. Bản cũ được giữ ở `DXP.RCS.PartLoader.bak`.
- **Bộ cài** không được sửa, chuyển hay xóa file nào đã có trong thư mục thư viện, chỉ tạo file thư viện còn thiếu; `InstallationTests` kiểm tra điều này. Khi gỡ, chỉ xóa theo tên những file đã cài, vì thư viện có thể nằm cùng thư mục với chương trình. Thử bộ cài mà không đụng tới máy thật: `PartLoader-Setup-<phiên bản>.exe --data <thư mục tạm>`, rồi chọn thư mục cài trong thư mục tạm.
- **Installed Libraries** (`AltiumLibraries.cs`): danh sách nằm trong registry, Altium đọc khi mở và ghi đè khi đóng, nên chỉ sửa được lúc Altium đã tắt. Khi Altium đang mở, thủ tục `AddLibraries` trong script thêm các file ghi ở `altium\libraries.txt` rồi chép danh sách sang `added.txt`. Gửi lệnh cho Altium làm cửa sổ Altium hiện lên trước, vì vậy PartLoader chỉ gửi khi `added.txt` chưa khớp.
- Thử giao diện mà không đụng tới thiết lập thật: `PartLoader.exe --data <thư mục tạm>`. Thư mục thư viện vẫn là thư mục mặc định cho tới khi bạn đổi trong **Cài đặt**.
- Đặt linh kiện dùng cách gọi `X2.EXE -RScriptingSystem:RunScript(...)`: Altium đang mở sẽ nhận lệnh, không mở thêm bản mới.
