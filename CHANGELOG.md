# Nhật ký thay đổi

## 1.21.1

- Thẻ nhiệt độ CPU, GPU gọn hơn: bỏ biểu đồ và phần bấm để mở rộng. Thay vào đó là vòng đo quanh icon, trạng thái (Mát, Bình thường, Nóng, Quá nóng) và số °C lớn hơn.

## 1.21.0

- **Linh vật đi dạo:** lúc rảnh, cứ 4–8 phút linh vật nhảy khỏi thanh, đi dọc mép trên taskbar, dừng nghịch rồi quay về ngủ một lát. Có ảnh dáng đi cho cả 5 con.
  - Chuột bấm xuyên qua linh vật nên không che thao tác nào. Bấm vào dấu chân trên thanh để gọi về.
  - Claude Code bắt đầu chạy thì nó tự chạy về làm việc.
  - Tắt hoặc xem thử ở Cài đặt → Linh vật.
- **Sửa:** mũ của Chim cánh cụt bị lệch sang trái khi nháy mắt.

## 1.20.0

- Thêm **tiếng Anh** cho toàn bộ app: Cài đặt → Hệ thống → Ngôn ngữ · Language. Đổi có hiệu lực ngay.
- Máy cài mới tự chọn theo Windows. Ai đang dùng bản cũ thì vẫn giữ tiếng Việt.
- Thêm `README.en.md`.
- **Sửa:** số phiên bản trong bảng cài đặt bị ghi cố định 1.18, giờ lấy đúng từ file `.exe`.

## 1.19.0

- Bảng thông tin (bấm chuột trái) có thêm hai thẻ nhiệt độ **CPU** và **GPU**, kèm đường biểu đồ. Không hiện trên thanh taskbar.
- CPU đọc qua driver ASUS (máy khác: vùng nhiệt của Windows), GPU đọc qua trình điều khiển GPU. Không cần quyền admin, chỉ đọc khi bảng đang mở.
- Bấm vào thẻ nhiệt độ để mở rộng: biểu đồ lớn tối đa 5 phút, kèm mức thấp nhất và cao nhất.
- Bảng mở mượt hơn: trượt lên từ phía taskbar trong khoảng 0,3 giây, các con số đếm lên tới giá trị hiện tại.

## 1.18.0

- **Bảng cài đặt mới** thay cho menu chuột phải cũ.
  - Mở ngay tại chỗ bảng thông tin, cùng nền, viền ngả màu theo mốc và trang trí theo mùa.
  - 7 mục: Hiển thị, Linh vật, Trang trí, Hiệu ứng, Mốc màu, Dữ liệu, Hệ thống.
  - Dùng công tắc bật/tắt, nút chọn giá trị, ô chọn linh vật có ảnh, thanh xem trước mốc màu.
  - Thay đổi có hiệu lực ngay. Esc để quay lại bảng thông tin, mũi tên lên/xuống để đổi mục.
- Chuột phải vào thanh hoặc icon khay giờ mở bảng cài đặt.
- **Sửa:** phụ kiện trang trí (mũ len, mũ Noel…) bị lệch khỏi đầu khi Husky, Gấu trúc, Sư tử và Chim cánh cụt ngủ.
- **Sắp lại thư mục:**
  - Mã nguồn chuyển vào `src/`, ảnh linh vật chuyển vào `assets/mascots/`. App vẫn đọc được thư mục `meo/` cũ.
  - Thêm build trên GitHub Actions và `build.cmd /ci`.
- **Tách mã nguồn:** file `ClaudeUsageTray.cs` khoảng 5.300 dòng được chia thành 26 file theo chức năng trong `src/` (App, Data, UI, Mascot, Decor). Nội dung code không đổi.
- **Gỡ code chết:** menu chuột phải cũ (`BuildMenu`, `MenuRenderer`, `RefreshChecks`) không còn được dùng nên đã xóa.

## 1.17.0

- Trang trí theo mùa (xuân, hạ, thu, đông) và ngày lễ (Tết, Trung thu, Giáng sinh, Năm mới, Valentine · 8/3 · 20/10, Halloween). Tết và Trung thu tính theo âm lịch.
- Mỗi chủ đề có hạt rơi, phụ kiện đội trên linh vật, đồ cầm tay và đồ trang trí ở góc bảng.

## 1.16.0

- Chọn linh vật: Mèo, Husky, Gấu trúc, Sư tử, Chim cánh cụt.

## 1.15.0

- Linh vật chuyển động trong bảng thông tin. Bấm vào linh vật để nó phản ứng.

## 1.9.0

- Linh vật dùng bộ ảnh vẽ tay (9 tư thế theo mốc và hoạt động).

## 1.8.0

- Mèo vẽ bằng code nằm trước vòng 5 giờ.

## 1.7.0

- Hiệu ứng:
  - chuyển động khi số liệu đổi;
  - chấm báo Claude Code đang chạy;
  - hiệu ứng khi giới hạn đặt lại.

## 1.1.0

- Tự làm mới token Claude Code khi hết hạn.

## 1.0.0

- Bản đầu tiên: hiện % phiên 5 giờ và tuần trên taskbar, đọc từ Claude Code hoặc `sessionKey` của claude.ai.
