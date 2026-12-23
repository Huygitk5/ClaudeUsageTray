# Claude Usage Tray

**Tiếng Việt** · [English](README.en.md)

Hiện % giới hạn **phiên 5 giờ** và **tuần** của Claude ngay trên taskbar Windows: một thanh nhỏ cạnh khay hệ thống, có linh vật chuyển động, đổi màu theo mốc và trang trí theo mùa.

- Viết bằng C# 5 (WinForms + GDI+), build bằng `csc.exe` có sẵn trong .NET Framework 4.x của Windows. Không cần cài Visual Studio hay .NET SDK.
- Đọc số liệu từ đăng nhập Claude Code có sẵn trên máy, hoặc từ `sessionKey` của claude.ai.
- Dữ liệu chỉ lưu trên máy bạn, tại `%APPDATA%\ClaudeUsageTray`.

> [!WARNING]
> App dùng hai endpoint **nội bộ, không chính thức** của Anthropic. Anthropic đổi endpoint thì app có thể ngừng chạy cho tới khi sửa code. Đây không phải sản phẩm của Anthropic.

## Cài đặt

1. Tải hoặc clone repo vào một chỗ cố định, ví dụ `C:\Tools\ClaudeUsageTray`. Đừng để trong Downloads rồi xóa, vì Windows khởi động app từ đường dẫn này.
2. Nhấp đúp `build.cmd`. Script biên dịch mọi file `.cs` trong `src\` thành `ClaudeUsageTray.exe`, nhúng ảnh linh vật vào file `.exe`, rồi chạy luôn.
3. Lần chạy đầu, app tự bật **Khởi động cùng Windows**. Tắt được ở Cài đặt → Hệ thống.

Nếu không muốn tự build, lấy file `.zip` ở mục **Releases** (do GitHub Actions build sẵn), giải nén rồi chạy `ClaudeUsageTray.exe`.

## Sử dụng

### Thanh trên taskbar

```
[vòng + đồng hồ] 26%  |  [vòng + lịch] 9%
```

- Đồng hồ là phiên 5 giờ, lịch là tuần. Vòng quanh icon đầy dần theo %.
- Màu đổi theo mốc: màu gốc (5 giờ xanh lá, tuần xanh dương) → vàng → cam → đỏ. Mốc mặc định 50 / 75 / 90%. Từ mốc cam, số % đổi màu và có thông báo; tới mốc đỏ báo thêm một lần.
- Viền thanh ngả màu theo mốc: nửa trái theo phiên 5 giờ, nửa phải theo tuần.
- Rê chuột: xem nhanh % và giờ đặt lại.
- **Chuột trái:** mở bảng thông tin. **Chuột phải:** mở bảng cài đặt.
- **Kéo giữa thanh:** dời sang trái/phải (app nhớ vị trí).
- **Kéo mép trái/phải**, hoặc giữ Ctrl và lăn chuột: đổi cỡ thanh (60–100%).
- Thanh tự ẩn khi có app toàn màn hình hoặc khi taskbar tự ẩn, và tự đổi chữ tối/sáng theo chế độ màu của taskbar.
- Muốn dùng icon khay thay cho thanh hoặc cùng với thanh: Cài đặt → Hiển thị.

### Bảng thông tin

- Linh vật đứng bên trái và chuyển động như ngoài thanh. Bên phải là phiên 5 giờ và tuần, với thanh tiến độ, giờ đặt lại và thời gian còn lại.
- Hai thẻ **CPU** và **GPU** hiện nhiệt độ kèm đường biểu đồ khoảng 1 phút gần nhất, cập nhật 2 giây/lần khi bảng đang mở. Thẻ chuyển cam từ 85°C, đỏ từ 95°C.
  - CPU: trên laptop ASUS đọc qua driver ATKACPI (chỉ đọc, không đổi thiết lập). Máy khác dùng vùng nhiệt chung của Windows và thẻ ghi là **Máy**.
  - GPU: lấy từ trình điều khiển GPU qua Windows (như Task Manager).
  - Không đọc được thì hiện "—".
  - **Bấm vào thẻ** để mở rộng: biểu đồ lớn tối đa 5 phút gần nhất, mức thấp nhất và cao nhất. Bấm lại để thu gọn, bấm thẻ kia để đổi.
- Các nút: Làm mới, Trang Usage, Cài đặt.
- Phím tắt: Esc để đóng, F5 để làm mới. Bấm ra ngoài bảng cũng đóng.

### Bảng cài đặt

Bấm **Cài đặt** trong bảng thông tin, hoặc chuột phải vào thanh/icon khay. Bảng cài đặt mở ngay tại chỗ bảng thông tin, cùng nền và màu viền. Mọi thay đổi có hiệu lực ngay, không cần bấm Lưu.

| Mục | Nội dung |
| --- | --- |
| Hiển thị | Thanh taskbar, icon khay 5 giờ / tuần, đặt lại vị trí và cỡ thanh |
| Linh vật | Bật/tắt linh vật và đi dạo, chọn 1 trong 5 con, xem thử phản ứng |
| Trang trí | Tự động theo ngày, tắt, hoặc chọn tay chủ đề; hạt rơi quanh thanh |
| Hiệu ứng | Chuyển động khi số liệu đổi, chấm báo Claude Code đang chạy, hiệu ứng khi giới hạn đặt lại |
| Mốc màu | 4 bộ mốc có sẵn, thanh xem trước kèm vị trí % hiện tại |
| Dữ liệu | Tần suất cập nhật, nguồn dữ liệu, tự làm mới token, sessionKey |
| Hệ thống | Ngôn ngữ (theo Windows / Tiếng Việt / English), khởi động cùng Windows, chi tiết và chẩn đoán, thoát app |

Phím tắt: Esc hoặc **‹ Cài đặt** để quay lại bảng thông tin; mũi tên lên/xuống để đổi mục.

### Linh vật

Có 5 con: Mèo, Husky, Gấu trúc, Sư tử, Chim cánh cụt. Tư thế đổi theo mốc của phiên 5 giờ:

| Mốc | Tư thế |
| --- | --- |
| Màu gốc | Cười vui |
| Vàng | Lo, đổ mồ hôi |
| Cam | Run rẩy |
| Đỏ | Kiệt sức, pin yếu |

- Khi Claude Code đang chạy (và chưa tới mốc đỏ), linh vật gõ phím. Khi giới hạn vừa đặt lại, nó ôm tim vài giây.
- Linh vật ngủ khi bạn không chạm chuột/phím 10 phút, hoặc khi app mất kết nối.
- Lúc rảnh, cứ 15–30 giây nó tự làm một hành động: thả tim, gõ phím, nháy mắt hoặc vẫy đuôi.
- Bấm vào linh vật: nó lần lượt thả tim → gõ phím → nháy mắt → vẫy đuôi.
- **Đi dạo:** cứ 4–8 phút, hoặc ngay trước khi ngủ vì bạn rời máy, linh vật nhảy lên mép trên taskbar, đi một đoạn, dừng nghịch rồi quay về ngủ một lát.
  - Bấm vào hai dấu chân trên thanh để gọi nó về. Claude Code bắt đầu chạy hoặc giới hạn vừa đặt lại thì nó tự chạy về.
  - Không đi khi có app toàn màn hình, khi Windows tắt Animation effects, hoặc khi taskbar không nằm ở cạnh dưới.

### Trang trí theo mùa và ngày lễ

- **Mùa:** Xuân tháng 1–3 · Hạ 4–6 · Thu 7–9 · Đông 10–12.
- **Ngày lễ** (được ưu tiên hơn mùa):
  - Tết Nguyên Đán: 23 tháng Chạp – mùng 7 tháng Giêng (âm lịch)
  - Trung thu: 10–15 tháng 8 âm lịch
  - Giáng sinh: 20–26/12
  - Năm mới: 31/12 – 2/1
  - Valentine 13–14/2 · 8/3 (7–8/3) · 20/10 (19–20/10)
  - Halloween: 29–31/10
- Mỗi chủ đề có: hạt rơi, phụ kiện đội trên linh vật, đồ cầm tay (lì xì, đèn ông sao) và đồ trang trí ở góc bảng.
- Âm lịch tính theo lịch âm Trung Hoa có sẵn trong Windows, nên rất hiếm năm lệch một ngày so với lịch Việt Nam.

### Hiệu ứng

- **Số liệu đổi:** vòng chạy mượt tới số mới, con số đếm theo, thanh lóe sáng một lần.
- **Chấm báo Claude Code đang chạy:** chấm cam ở góc vòng 5 giờ. App chỉ nghe Windows báo file log trong `%USERPROFILE%\.claude\projects` vừa được ghi, không đọc nội dung, không gọi mạng. Chỉ nhận ra Claude Code, không nhận ra claude.ai hay app Claude.
- **Giới hạn đặt lại:** vòng "xả" về 0 rồi bùng sáng.
- Nếu Windows tắt *Settings → Accessibility → Visual effects → Animation effects*, app tự bỏ chuyển động.
- **Mở bảng thông tin:** trượt lên từ phía taskbar trong khoảng 0,3 giây, các con số đếm lên.
- App chỉ vẽ khung hình khi đang có hiệu ứng, nên gần như không tốn CPU lúc bình thường.

## Nguồn dữ liệu

App thử lần lượt theo thứ tự sau.

**A. Claude Code (khuyên dùng).** Nếu máy đã đăng nhập Claude Code, app đọc token trong `%USERPROFILE%\.claude\.credentials.json`.
- Khi token hết hạn, app tự làm mới bằng refresh token và ghi token mới vào lại file đó, giống cách Claude Code làm. Tắt được ở Cài đặt → Dữ liệu.
- Nếu vẫn báo lỗi: bấm vào dòng lỗi trong bảng thông tin để xem chi tiết. Thường chỉ cần mở Claude Code và gõ `/login` để đăng nhập lại.

**B. claude.ai.** Vào Cài đặt → Dữ liệu → **Nhập…** rồi dán `sessionKey`.
- Cách lấy: mở claude.ai trên Chrome/Edge → F12 → tab Application → Cookies → `https://claude.ai` → dòng `sessionKey`.
- Khóa được mã hóa bằng DPAPI và chỉ lưu trong `%APPDATA%\ClaudeUsageTray\config.json`.

> [!CAUTION]
> `sessionKey` tương đương mật khẩu đăng nhập. Đừng chia sẻ, và đừng commit file `config.json` (đã có trong `.gitignore`).

**Lưu ý về tần suất gọi API:**
- Anthropic chỉ công bố % đã dùng, không công bố số token của gói Pro/Max, nên app hiển thị %, giống trang Settings → Usage trên claude.ai.
- Mặc định app cập nhật 10 phút/lần (tối thiểu 5 phút). Endpoint usage giới hạn tần suất rất gắt (HTTP 429).
- Khi bị 429, app giãn cách 10 → 20 → 40 → 60 phút, vẫn hiện số cũ kèm ghi chú, và chặn nút Làm mới tới lúc được thử lại.
- Các công cụ khác đọc usage bằng cùng tài khoản (statusline của Claude Code, ccusage…) dùng chung hạn mức gọi này.
- App nhớ số liệu gần nhất trong `%APPDATA%\ClaudeUsageTray\cache.json`, nên mở lại hoặc build lại vẫn hiện ngay số cũ, không gọi API dồn dập.

## Đổi ảnh linh vật

Ảnh nằm trong `assets\mascots\`, gồm `meo.png`, `husky.png`, `panda.png`, `lion.png` và `penguin.png`. `build.cmd` nhúng các ảnh này và ảnh dáng đi vào `.exe`.

- **Định dạng:** mỗi ảnh là một dải 9 ô ngang, mỗi ô 228 × 180 (tỉ lệ 380 × 300); chân linh vật ở 290/300 chiều cao ô.
- **Thứ tự ô:** vui, hơi lo, lo lắng, kiệt sức, ôm tim, ngủ, nháy mắt, gõ phím, vẫy đuôi.
- **Thử ảnh mới không cần build:** để ảnh ở `assets\mascots\` cạnh file `.exe` rồi mở lại app. Ảnh đặt cạnh `.exe` được ưu tiên hơn ảnh đã nhúng.
- **Dáng đi:** `<tên>-walk.png`, dải 8 ô cùng cỡ, mặt hướng sang phải, một chu kỳ bước. Thiếu ảnh này thì linh vật không đi dạo.
- Thiếu ảnh thì app tự dùng mèo vẽ bằng code.
- Vị trí phụ kiện trang trí trên đầu từng con, ở từng tư thế, nằm trong bảng `anchors` ở `src\Decor\Decor.Draw.cs`.

## Cấu trúc thư mục

```
├─ src/
│  ├─ Program.cs                 điểm khởi động (chạy một bản duy nhất)
│  ├─ AssemblyInfo.cs            tên và số phiên bản
│  ├─ Config.cs                  cài đặt, lưu ở %APPDATA%\ClaudeUsageTray\config.json
│  ├─ Lang.cs                    chữ tiếng Anh và cách chọn ngôn ngữ
│  ├─ App/
│  │  ├─ TrayApp.cs              khung ứng dụng, bộ nhớ đệm, khởi động cùng Windows
│  │  ├─ TrayApp.Fetch.cs        lịch lấy số liệu, giãn cách khi bị 429, thông báo
│  │  ├─ TrayApp.Display.cs      cập nhật thanh, bảng và icon khay
│  │  └─ TrayApp.Settings.cs     các thao tác mà bảng cài đặt gọi tới
│  ├─ Data/
│  │  ├─ UsageClient.cs          gọi API (Claude Code / claude.ai), làm mới token
│  │  ├─ UsageModels.cs          kiểu dữ liệu: số liệu, lỗi HTTP, bộ nhớ đệm
│  │  ├─ ActivityWatcher.cs      nhận biết Claude Code đang chạy
│  │  ├─ ThermalSensor.cs        đọc nhiệt độ máy từ Windows
│  │  ├─ AsusSensor.cs           đọc nhiệt độ CPU/GPU trên laptop ASUS
│  │  └─ GpuSensor.cs            đọc nhiệt độ GPU từ Windows
│  ├─ UI/
│  │  ├─ PillWindow*.cs          thanh trên taskbar (khung, vẽ, hiệu ứng, linh vật)
│  │  ├─ UsagePopup*.cs          bảng thông tin và bảng cài đặt
│  │  ├─ ISettingsHost.cs        giao tiếp giữa bảng cài đặt và ứng dụng
│  │  ├─ Layered.cs              cửa sổ trong suốt, font, vòng tiến độ
│  │  └─ Palette.cs              màu theo mốc, chế độ sáng/tối
│  ├─ Mascot/
│  │  ├─ MascotSprites.cs        đọc và cắt dải ảnh linh vật
│  │  └─ Mascot.cs               mèo vẽ bằng code (dùng khi thiếu ảnh)
│  └─ Decor/
│     ├─ Decor.cs                chủ đề theo mùa/ngày lễ, âm lịch, hình vẽ
│     └─ Decor.Draw.cs           vẽ hạt rơi, góc bảng, phụ kiện trên linh vật
├─ assets/mascots/               ảnh linh vật (9 tư thế và dáng đi), nhúng vào .exe khi build
├─ .github/workflows/build.yml   build trên GitHub Actions, đăng bản phát hành khi gắn tag
├─ build.cmd                     build (và chạy) trên máy; `build.cmd /ci` chỉ build
├─ CHANGELOG.md
└─ README.md
```

Các lớp lớn (`PillWindow`, `UsagePopup`, `TrayApp`, `Decor`) được chia thành nhiều file bằng `partial class`. File thêm vào `src\` được build tự động, không cần sửa `build.cmd`.

`ClaudeUsageTray.exe` được tạo ở thư mục gốc và không đưa lên git (xem `.gitignore`). Nó nằm ở gốc để đường dẫn **Khởi động cùng Windows** đã lưu không bị đổi.

## Phát triển

- **Build:** chạy `build.cmd`. Mã nguồn phải giữ cú pháp C# 5 (không dùng `$"…"`, `?.`, `=>` cho thân hàm…) vì `csc.exe` của .NET Framework 4.x chỉ hiểu tới C# 5. Mỗi file cần khối `using` riêng (C# 5 không có `global using`).
- **Thêm hoặc sửa chữ trên giao diện:** viết tiếng Việt trong `L.T("…")` (hoặc `L.F("… {0}", x)`), rồi thêm cặp Việt – Anh vào bảng trong `src\Lang.cs`.
- **Kiểm tra tự động:** mỗi lần push hoặc mở pull request, GitHub Actions build trên `windows-latest` và để file `.zip` trong mục Artifacts của lần chạy.
- **Phát hành:** sửa `AssemblyVersion` trong `src\AssemblyInfo.cs`, ghi vào `CHANGELOG.md`, rồi gắn tag:

  ```
  git tag v1.18.0
  git push origin v1.18.0
  ```

  Workflow sẽ tự tạo Release kèm `ClaudeUsageTray.zip`.

## Gỡ bỏ

Cài đặt → Hệ thống → tắt **Khởi động cùng Windows** → **Thoát**. Sau đó xóa thư mục app và `%APPDATA%\ClaudeUsageTray`.
