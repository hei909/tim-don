# Tìm Đơn

App Windows của In Thành Đạt: bấm **Win + T**, gõ mã đơn, thấy ngay folder của đơn trên server.

**[Tải bộ cài mới nhất](https://github.com/hei909/tim-don/raw/main/tai-ve/CaiDat-TimDon.exe)** (Windows 10, 11, 64 bit)

![Tìm Đơn](anh/xem-truoc.png)

## Làm được gì

- Tìm folder đơn theo mã, ngày, tháng, năm. Gõ tới đâu hiện tới đó.
- Khung file dùng như Explorer: tạo folder, đổi tên, copy, dán, kéo thả, xóa (có Hoàn tác).
- Xem nhanh PDF, AI, PSD, ảnh, Word, Excel.
- Chi tiết file: dung lượng, khổ thành phẩm, khổ trang, số trang, pixel, dpi, hệ màu. Folder thì hiện bên trong có gì.
- Copy ra Desktop hoặc nơi hay lưu, đưa file in ngược lên đơn.
- Tự chạy ẩn khi bật máy. Mỗi lần bấm phím tắt là một cửa sổ mới, đóng là tắt hẳn cửa sổ đó, như Explorer.
- Lưu mật khẩu server trong kho mật khẩu của Windows (Credential Manager) để tự đăng nhập, không ghi ra file.

## Cài

1. Tải file ở trên, bấm đúp, bấm **Cài đặt**. Không cần quyền quản trị.
2. Windows hiện bảng "Windows protected your PC" thì bấm **More info**, rồi **Run anyway**.
3. Lần đầu mở, nhập đường dẫn server vào ô **Server và folder gốc**, ví dụ `\\ten-server`.

App tự nâng cấp khi có bản mới ở kho này. Gỡ trong Settings > Apps của Windows.

## Ra bản mới (cho người làm app)

1. Sửa mã trong `nguon/`, tăng số bản ở `nguon/Program.cs`.
2. Chạy `nguon/build.bat` trên Windows, được `TimDon.exe`.
3. Chép vào `tai-ve/TimDon-<số bản>.exe` và `tai-ve/CaiDat-TimDon.exe`.
4. Sửa `phien-ban.txt`: số bản, đường dẫn file, mã SHA-256, ghi chú. Đẩy file exe và `phien-ban.txt` lên cùng một lượt.

Máy đang dùng kiểm tra `phien-ban.txt` lúc mở app và mỗi 3 giờ, tải về, so mã SHA-256, chạy thử bản mới rồi mới thay bản cũ.

Đừng ghi tên server, tài khoản hay mật khẩu vào kho này. Bộ cài nội bộ đọc các mục đó từ `macdinh.txt` để cạnh file cài đặt.

## Thư viện dùng kèm

- [pdfium](https://pdfium.googlesource.com/pdfium/) để đọc PDF, giấy phép trong `nguon/thuvien/GIAY-PHEP-pdfium.txt`.
- Font [Be Vietnam Pro](https://github.com/bettergui/BeVietnamPro), giấy phép OFL trong `nguon/fonts/OFL.txt`.
