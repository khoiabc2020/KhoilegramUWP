# Đối chiếu Khoilegram với Telegram Android

## Rà soát ngày 21/12/2026

Đối chiếu mã UWP với báo cáo REA 13.4.5 bên dưới và các tệp Java ở `scratch/Khoilegram-search-reference`. Chưa tìm lại được APK Telegram để quét mới. Các dòng ghi “có” chỉ xác nhận đường xử lý trong mã. Chưa kiểm thử trên điện thoại hoặc tài khoản thật.

| Khu vực | Kết quả hiện tại | Còn cần làm hoặc xác minh |
| --- | --- | --- |
| Chat | Enter mặc định xuống dòng. Khi sửa tin, bỏ qua tùy chọn gửi bằng Enter như ChatActivityEnterView.java. Có sao chép và trích dẫn. | Thử bàn phím ảo, phím cứng, gợi ý và chọn một phần văn bản. Kiểm tra tin legacyprojectsnews/2754 bằng TDLib. |
| Media | SharedMediaLayout.java cuộn đến mốc. UWP cuộn trực tiếp nếu đã tải, nếu chưa thì tìm từ cuối ngày theo giờ địa phương và tải tiếp về trước. | Thử ngày trống, ngày trước tin đầu tiên, đổi chat khi lịch mở. Chưa có hiệu ứng làm nổi bật và tải hai chiều quanh mốc. |
| Đính kèm | Thêm tạo checklist cho tài khoản và chat đủ quyền. ChecklistContent đã hỗ trợ đánh dấu hoàn thành. | Thử gửi, trả lời và hẹn giờ. Chưa thấy UI bổ sung việc vào danh sách đã gửi. |
| Danh sách chat và nhóm | Có mốc chưa đọc, ForumTopicsPage có tạo, sửa, ghim và đóng chủ đề. | Kiểm tra mốc khi mở lại nhóm nhiều tin, chuyển chủ đề và phân trang. |
| Stories | MainPage.Stories, ProfileStoriesPopup và PostStoryPopup có hiển thị, đăng và truy vấn tương tác. | Thử bàn phím trên màn hình thấp, đổi hướng và đăng media. |
| Hồ sơ và cài đặt | Có danh sách phiên đăng nhập, quà tặng đã nhận, giao dịch Stars và tạo chat bí mật. | Kiểm tra avatar khi thiếu ảnh, biểu tượng Saved Messages, tên ứng dụng trong phiên mới và bản dịch Thổ Nhĩ Kỳ. |
| Đăng nhập | Có định dạng số điện thoại khi nhập và dán. | Thử mã +49 và +58. Chưa thấy UI passkey. |
| Bot và gọi | Chưa tìm thấy luồng OpenWebApp hoặc JoinGroupCall hoàn chỉnh trong mã UI đã đọc. | Kiểm tra Mini Apps, tham gia gọi nhóm từ liên kết, nhận cuộc gọi khi app đóng. |
| Push | Người dùng xác nhận WNS hoạt động ngày 21/12/2026. | Đã bỏ khỏi danh sách lỗi đang xử lý. Lỗi 400 thuộc báo cáo lịch sử. |
| Tìm kiếm, danh bạ và điều hướng | Chưa đo lại giao diện theo cùng kích thước màn hình. | So kết quả tìm kiếm, tab, cử chỉ và bố cục trên máy thật trước khi kết luận tương đương. |

## Báo cáo lịch sử

Khoilegram **26.11.6340.0** là bản được rà soát. Mốc Android là APK **13.4.5** do người dùng cung cấp, ảnh chụp nhóm có chủ đề và mã nguồn Telegram Android tại commit [`7606ec2c`](https://github.com/TelegramMessenger/Telegram-Android/tree/7606ec2c479e52973bb7f6bee76ce30dfa925370). REA đã đọc base APK và split tài nguyên. Những khác biệt về kích thước, hiệu ứng và cử chỉ bên dưới dựa trên XAML, mã Android và ảnh tham chiếu. Chưa có ảnh của hai app ở cùng độ phân giải và trạng thái để đo sai lệch từng pixel.

## Cập nhật .6347

Khoilegram có lịch sử cuộc gọi, hàng reaction trong menu nhấn giữ, bảng đính kèm dạng lưới, thanh avatar chuyển nhóm có chủ đề và nút bật ô tự xem video. Bản .6346 tải danh mục media đang mở theo từng trang và thêm lối tắt Thành viên, Chủ đề, Media trong thông tin nhóm.

Còn thiếu luồng tham gia cuộc gọi nhóm qua liên kết, reaction emoji tùy chỉnh có chuyển động và các trạng thái sửa ảnh/video nâng cao trước khi gửi. Kiểm thử cuộn nhanh, xem media và mở lối tắt nhóm trên x3 cần thao tác trên máy.

## Tính năng

| Khu vực | Khoilegram hiện tại | Phần còn thiếu |
| --- | --- | --- |
| Nhóm có chủ đề | Có danh sách chủ đề, số chưa đọc, tìm theo tên, phân trang và mở lịch sử của chủ đề bằng TDLib. | Tạo, đổi tên, ghim, đóng và quản lý chủ đề. Ảnh nhóm ở thanh bên hiện giới hạn ở các nhóm có chủ đề trong danh sách chat chính. |
| Stories | Chưa thấy luồng tải, xem hoặc đăng Stories được nối vào UI. | Hàng Stories trên danh sách chat, vòng trạng thái đã xem, trình xem ảnh/video, đánh dấu đã xem và đăng tin. |
| Đăng nhập | Có số điện thoại, QR, mật khẩu xác minh hai bước và trạng thái nhập địa chỉ hoặc mã email. | Passkeys. APK Android có `PasskeysActivity`; phía UWP chưa có màn hình đăng ký hay xác thực passkey. |
| Bot và Mini Apps | Có bot, nút URL và kết quả inline. | Khởi chạy Mini Apps bằng TDLib, phiên đăng nhập của Mini App và giao diện điều hướng bên trong. |
| Gọi | Có đường dẫn gọi cá nhân qua TgCalls ARM. | Chưa thấy luồng tham gia voice chat nhóm hoàn chỉnh trong UI. Chuông cuộc gọi khi app đóng còn phụ thuộc push và cần thử trên máy. |
| Thông báo | Có thông báo khi app xử lý cập nhật. | WNS khi app đóng. Log đã ghi `registerDevice` lỗi `400`; bản hiện tại chưa được xác nhận nhận push từ Telegram khi tắt hẳn. |
| Nội dung tin nhắn | Có poll, sticker, GIF, media, tin ghim và kết quả tìm kiếm. Checklist nhận về có hiển thị và hỗ trợ đánh dấu khi đủ quyền. | Tạo checklist, các kiểu Rich Text còn thiếu và kiểm tra hành vi với tệp, album hoặc trích dẫn trong các chủ đề. |
| Hồ sơ và media | Có hồ sơ, hành động nhắn/gọi và các danh mục media dùng chung. | Phần quà tặng, Stars và một số hành động Premium chưa có luồng tương ứng trong các màn đã rà. |

## Giao diện Android

| Màn hình | Khác biệt còn thấy |
| --- | --- |
| Thanh dưới | Android dùng nền kính có lớp mờ, trạng thái chọn có chuyển động và đổi một số tab theo cấu hình tài khoản. Khoilegram dùng nền tĩnh và giữ đúng yêu cầu bốn tab **Danh bạ, Cuộc gọi, Chat, Cài đặt**. Hồ sơ mở trong Cài đặt. |
| Danh sách chat | Android dùng thanh tab nổi, nút soạn nổi ở nhiều trạng thái, phần thư mục có cuộn và chuyển động riêng. Khoilegram để Soạn trên header, giữ danh sách và thao tác chọn của UWP. Cần đối chiếu lại chiều cao hàng, vị trí avatar, thời gian và huy hiệu chưa đọc trên x3. |
| Danh bạ | Bản .6342 dùng chung bố cục giữa danh sách và kết quả tìm, có nút tìm, sắp xếp và thêm liên hệ trên header. Android có thêm thanh chữ cái cuộn nhanh và nút thêm nổi. [ContactsActivity](https://github.com/TelegramMessenger/Telegram-Android/blob/7606ec2c479e52973bb7f6bee76ce30dfa925370/TMessagesProj/src/main/java/org/telegram/ui/ContactsActivity.java). |
| Search | Khoilegram đã có ô tìm bo góc, Xóa/Hủy, bộ lọc và ô lọc có thể bỏ. Android còn có thanh danh mục riêng và nội dung kết quả trình bày theo từng loại, ví dụ thư viện ảnh dạng lưới. Khoilegram vẫn hiển thị phần lớn kết quả cùng một danh sách. |
| Màn chat | Header, nút ghi âm và ô soạn đã dùng chung màu xanh. So với Android, khoảng cách giữa cụm nút, bố cục trả lời, bảng emoji và chuyển động khi mở danh sách ảnh/tệp vẫn theo UWP. Thanh hệ thống dưới cùng do Windows Mobile quản lý. |
| Nhóm có chủ đề | Android trong ảnh có thanh avatar bên trái, tên chủ đề có thể chiếm hai dòng, kèm trạng thái ghim/đọc và thời gian theo hàng. Khoilegram có thanh đổi nhóm, tên chủ đề tối đa hai dòng, dấu ghim, huy hiệu chưa đọc và tên người gửi gần nhất. Cần so lại mật độ hàng, icon chủ đề và hành vi quay lại danh sách. |
| Hồ sơ | Android có ảnh phủ phần đầu màn hình và phần nút thao tác thay đổi khi cuộn. Khoilegram hiện dùng thẻ hồ sơ, các nút chính và media bên dưới. |
| Cài đặt | Bản hiện tại dùng icon từ bộ iOS theo yêu cầu trước đó. Android khác cách nhóm mục, icon và bố cục ở các trang con, gồm thông báo, quyền riêng tư, thiết bị và dung lượng. |
| Khởi động | Splash .6340 dùng nền trống dựa trên định nghĩa khởi động của iOS. Chuyển cảnh mở app và thanh trạng thái của Android còn cần đối chiếu bằng ảnh hoặc video từ hai máy. |

## Kiểm thử trên x3

- Đã kiểm tra gói ARM có đúng phiên bản, chữ ký, 29 icon iOS và các ảnh splash theo thang DPI. Device Portal xác nhận cài đặt và mở bản .6340. Log cho thấy tài khoản đã đăng nhập từ trước vào được danh sách chat.
- Kiểm tra đầu tiên trên tài khoản có nhóm chủ đề là vào nhóm, mở hai chủ đề có nội dung khác nhau, quay lại và tải thêm. Kiểm tra Search bằng cách gõ nhanh rồi Hủy để xác nhận kết quả cũ biến mất.
- Các màn có thể chỉnh tiếp mà không đổi luồng đăng nhập là danh sách chat, hàng chủ đề, bố cục kết quả Search và hồ sơ. Stories, Mini Apps, Passkeys và WNS cần xử lý API hoặc khả năng nền tảng riêng.
