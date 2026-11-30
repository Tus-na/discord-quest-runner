# Discord Quest Runner

Công cụ siêu nhẹ (~6 KB) giúp giả lập tiến trình game trên Windows để hoàn thành các nhiệm vụ **Discord Quest** mà không cần tải toàn bộ dữ liệu game.

> **Disclaimer:** Dự án này chỉ phục vụ mục đích học tập và thử nghiệm. Công cụ chỉ tạo một cửa sổ đồng hồ đếm ngược cục bộ trên hệ điều hành và không can thiệp hay sửa đổi client Discord. Người dùng tự chịu trách nhiệm tuân thủ Điều khoản dịch vụ (ToS) của Discord.

## Cách sử dụng

### Cách 1: Tải nhánh theo từng game trên GitHub
1. Chuyển sang **Branch** tương ứng với tựa game của Quest (ví dụ: `valorant`, `genshin-impact`).
2. Bấm **Code** → **Download ZIP** và giải nén ra máy.
3. Giữ nguyên cấu trúc thư mục bên trong và chạy file `.exe`.
4. Một cửa sổ đếm ngược `15:00` sẽ hiện ra và tự động đóng khi hết giờ (bạn cũng có thể bấm `X` để tắt sớm bất cứ lúc nào).
   - Tuỳ chọn: có thể truyền số phút qua tham số dòng lệnh, ví dụ `VALORANT-Win64-Shipping.exe 30`.

### Cách 2: Chạy trực tiếp bằng Launcher cục bộ (tự tra Discord `detectable` API)
Nếu bạn đã clone/tải nhánh `main` về máy Windows, chỉ cần mở đúp **`run-quest.bat`** (hoặc chạy `scripts/run-quest.ps1`):
- Hỗ trợ **Live Autocomplete** ngay khi đang gõ tên game (dùng phím `↑` / `↓` + `Enter` để chọn, `Tab` để điền tên), hỗ trợ viết tắt (như `lol`, `hsr`, `zzz`), nhiều từ khóa, và tự gợi ý gần đúng (fuzzy) khi gõ sai chính tả.
- Script tự tra cứu danh sách game công khai của Discord (`https://discord.com/api/v9/applications/detectable`) kết hợp `games.json`, biên dịch `src/timer.cs`, tạo đúng thư mục + file `.exe` trong `%TEMP%`, chạy đếm ngược và tự động dọn dẹp sau khi đóng.
- Hỗ trợ truyền tham số nhanh qua PowerShell:
  ```powershell
  .\scripts\run-quest.ps1 -Game "Valorant" -Minutes 15
  ```

## Tính minh bạch & Bảo mật

- Toàn bộ file `.exe` trong các nhánh đều được biên dịch tự động trực tiếp từ file mã nguồn mở [`src/timer.cs`](src/timer.cs) thông qua **GitHub Actions** trên máy chủ Windows của GitHub.
- Không chứa mã độc, không kết nối mạng, tiêu thụ ~0% CPU.

## Thêm game mới (Dành cho Maintainer)

1. Chạy script tra cứu đường dẫn chuẩn từ Discord API:
   ```bash
   python scripts/fetch_game_path.py "Ten Game"
   ```
2. Thêm object tương ứng vào `games.json` (`exe_path` có thể là chuỗi đơn hoặc mảng các đường dẫn) và push lên nhánh `main`.
3. GitHub Actions sẽ tự động build và tạo/cập nhật nhánh tương ứng sau vài giây.
