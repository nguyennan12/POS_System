"""Build the reusable WPF management views from explicit, typed field layouts."""
from pathlib import Path
from html import escape
from xml.dom import minidom
import re

root=Path(__file__).resolve().parents[1]
target=root/'src/POS.WinUI/Views/Operations'
target.mkdir(parents=True,exist_ok=True)

def field(label, prop, kind='text', width=256, extra=''):
    if kind=='date':control=f'<DatePicker SelectedDate="{{Binding {prop}, Mode=TwoWay}}" Height="44" {extra}/>'
    elif kind=='password':control=f'<password:PasswordInputField Password="{{Binding {prop}, Mode=TwoWay, UpdateSourceTrigger=PropertyChanged}}" Height="50" {extra}/>'
    elif kind=='check':control=f'<CheckBox Content="{escape(label)}" IsChecked="{{Binding {prop}}}" MinHeight="44" {extra}/>'
    else:control=f'<TextBox Text="{{Binding {prop}, UpdateSourceTrigger=PropertyChanged}}" Style="{{StaticResource WorkspaceInput}}" {extra}/>'
    if kind=='password' and 'Pin' in prop:control=control.replace(' Height="50"', ' PlaceholderText="Nhập PIN 6 chữ số" Height="50"')
    return f'<StackPanel Width="{width}" Margin="0,0,16,16"><TextBlock Text="{escape(label)}" Style="{{StaticResource WorkspaceLabel}}"/>{control}</StackPanel>'

def combo(label, items, selected, display='Name', value=None, width=280,extra='',template=''):
    binding=f'SelectedValue="{{Binding {selected}, Mode=TwoWay}}" SelectedValuePath="{value}"' if value else f'SelectedItem="{{Binding {selected}, Mode=TwoWay}}"'
    show=f'DisplayMemberPath="{display}"' if not template else ''
    return f'<StackPanel Width="{width}" Margin="0,0,16,16"><TextBlock Text="{escape(label)}" Style="{{StaticResource WorkspaceLabel}}"/><ComboBox ItemsSource="{{Binding {items}}}" {binding} {show} Style="{{StaticResource WorkspaceCombo}}" {extra}>{template}</ComboBox></StackPanel>'

def button(label, command, primary=False, permission=None, extra=''):
    gate=f'Visibility="{{auth:HasPermission \'{permission}\'}}"' if permission else ''
    both=bool(gate and 'Visibility=' in extra)
    result=f'<Button Content="{escape(label)}" Command="{{Binding {command}Command}}" Style="{{StaticResource {"PrimaryButtonStyle" if primary else "OutlineButtonStyle"}}}" Height="44" Padding="16,0" MinWidth="112" Margin="0,0,8,12" {"" if both else gate} {extra}/>'
    if primary:
        result=result.replace(f' Content="{escape(label)}"', '').replace('/>', f'><TextBlock Text="{escape(label)}" Margin="16,0"/></Button>')
    return f'<StackPanel {gate}>{result}</StackPanel>' if both else result

def wrap(content,extra=''):return f'<WrapPanel {extra}>{content}</WrapPanel>'
def note(text):return f'<TextBlock Text="{escape(text)}" TextWrapping="Wrap" Foreground="{{StaticResource TextMutedBrush}}" FontSize="13" Margin="0,0,0,12"/>'
def card(title,content,extra=''):return f'<Border Style="{{StaticResource WorkspaceCard}}" {extra}><StackPanel><TextBlock Text="{escape(title)}" Style="{{StaticResource WorkspaceHeading}}"/>{content}</StackPanel></Border>'
def table(items, columns, selected=None, extra=''):
    selection=f'SelectedItem="{{Binding {selected}, Mode=TwoWay}}"' if selected else ''
    cols=''
    for label,prop,width in columns:
        fmt = ', Converter={StaticResource WorkspaceDate}' if prop.endswith(('At','From','To')) or prop=='OccurredAt' else ', Converter={StaticResource WorkspaceDate}' if prop=='ExpiryDate' else ', StringFormat=N0' if any(x in prop for x in ['Price','Amount','Revenue','Discount','Tax','Total','StockValue']) else ''
        if prop in ['IsActive','IsSystemRole']:
            cols+=f'<DataGridCheckBoxColumn Header="{escape(label)}" Binding="{{Binding {prop}, Mode=OneWay}}" Width="{width}"/>'
        else:
            cols+=f'<DataGridTextColumn Header="{escape(label)}" Binding="{{Binding {prop}{fmt}}}" Width="{width}"/>'
    return f'<StackPanel><TextBlock Text="Chưa có dữ liệu hiển thị. Chọn bộ lọc và tải dữ liệu nếu cần." TextWrapping="Wrap" Foreground="{{StaticResource TextMutedBrush}}" Margin="0,0,0,12"><TextBlock.Style><Style TargetType="TextBlock"><Setter Property="Visibility" Value="Collapsed"/><Style.Triggers><MultiDataTrigger><MultiDataTrigger.Conditions><Condition Binding="{{Binding {items}.Count}}" Value="0"/><Condition Binding="{{Binding IsLoading}}" Value="False"/><Condition Binding="{{Binding Error}}" Value="{{x:Null}}"/></MultiDataTrigger.Conditions><Setter Property="Visibility" Value="Visible"/></MultiDataTrigger></Style.Triggers></Style></TextBlock.Style></TextBlock><DataGrid ItemsSource="{{Binding {items}}}" {selection} Style="{{StaticResource WorkspaceTable}}" {extra}><DataGrid.Columns>{cols}</DataGrid.Columns></DataGrid></StackPanel>'
def pager():return wrap(button('Trang trước','Previous')+f'<TextBlock Text="{{Binding PageText}}" VerticalAlignment="Center" Margin="8,0,16,12" Foreground="{{StaticResource TextMutedBrush}}"/>'+button('Trang sau','Next'), 'Margin="0,12,0,0" IsEnabled="{Binding CanChangeContext}"')
def visible(prop):return f'Visibility="{{Binding {prop}, Converter={{StaticResource BoolToVis}}}}"'
def view(name,content):
    xml=f'''<UserControl x:Class="POS.WinUI.Views.Operations.{name}View"
 xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
 xmlns:auth="clr-namespace:POS.WinUI.Resources.Markup" xmlns:password="clr-namespace:POS.WinUI.Views.Auth.Components">
 <ScrollViewer VerticalScrollBarVisibility="Auto" HorizontalScrollBarVisibility="Disabled" Padding="0,0,8,0">
  <StackPanel Margin="0,0,0,16">
   <ProgressBar Height="4" IsIndeterminate="True" Margin="0,0,0,16" {visible('IsLoading')}/>
   <Border Background="{{StaticResource DangerBgBrush}}" BorderBrush="{{StaticResource DangerBorderBrush}}" BorderThickness="1" CornerRadius="12" Padding="16" Margin="0,0,0,16" Visibility="{{Binding Error, Converter={{StaticResource NullOrEmptyToVis}}}}"><TextBlock Text="{{Binding Error}}" Foreground="{{StaticResource DangerTextBrush}}" TextWrapping="Wrap"/></Border>
   <Border Background="{{StaticResource PrimaryLightBrush}}" CornerRadius="12" Padding="16" Margin="0,0,0,16" Visibility="{{Binding ToastMessage, Converter={{StaticResource NullOrEmptyToVis}}}}"><TextBlock Text="{{Binding ToastMessage}}" Foreground="{{StaticResource TextPrimaryBrush}}" TextWrapping="Wrap"/></Border>
   <StackPanel IsEnabled="{{Binding CanInteract}}">{content}</StackPanel>
  </StackPanel>
 </ScrollViewer>
</UserControl>
'''
    (target/f'{name}View.xaml').write_text(minidom.parseString(xml).toprettyxml(indent='    ').split('\n',1)[1],encoding='utf-8')
    (target/f'{name}View.xaml.cs').write_text(f'using System.Windows.Controls;\nnamespace POS.WinUI.Views.Operations;\npublic partial class {name}View : UserControl\n{{\n    public {name}View() => InitializeComponent();\n}}\n',encoding='utf-8')

# Suppliers: master list, explicit editor, payment history and optional invoice association.
supplier_filter=wrap(field('Tìm tên / SĐT nhà cung cấp','Search')+combo('Trạng thái','Statuses','Status',value='Code')+button('Tìm kiếm','Search'), 'IsEnabled="{Binding CanChangeContext}"')
supplier_list=table('Suppliers',[('Tên nhà cung cấp','Name','2*'),('Người liên hệ','ContactName','*'),('Điện thoại','Phone','*'),('Mã số thuế','TaxCode','*'),('Hoạt động','IsActive','100')],'Selected', 'IsEnabled="{Binding CanChangeContext}"')
supplier_actions=wrap(button('Xem chi tiết','Details')+button('Thêm nhà cung cấp','New',True,'suppliers:manage')+button('Sửa thông tin','Edit',permission='suppliers:manage')+button('Xóa nhà cung cấp','Delete',permission='suppliers:manage'))
supplier_form=wrap(''.join(field(l,p) for l,p in [('Tên nhà cung cấp *','Name'),('Mã số thuế','TaxCode'),('Người liên hệ','ContactName'),('Điện thoại','Phone'),('Email','Email'),('Địa chỉ','Address'),('Điều khoản công nợ','CreditTerms')])+field('Đang hoạt động (khi sửa)','Active','check',extra='IsEnabled="{Binding CanChangeSupplierStatus}"'),'IsEnabled="{Binding IsEditing}"')
voucher_template='<ComboBox.ItemTemplate><DataTemplate><TextBlock><Run Text="{Binding CreatedAt, StringFormat=dd/MM/yyyy}"/><Run Text=" — "/><Run Text="{Binding TotalAmount, StringFormat=N0}"/><Run Text=" đ"/></TextBlock></DataTemplate></ComboBox.ItemTemplate>'
payment=wrap(field('Số tiền thanh toán (đ) *','PaymentAmount')+combo('Phương thức','PaymentMethods','PaymentMethod',value='Code')+combo('Phiếu nhập (không bắt buộc)','Vouchers','PaymentVoucher',template=voucher_template)+button('Bỏ chọn phiếu','ClearVoucher')+field('Ghi chú thanh toán','PaymentNote',width=528)+button('Ghi nhận thanh toán','Pay',True,'suppliers:pay'))
view('SuppliersWorkspace',card('Danh sách nhà cung cấp',supplier_filter+supplier_list+pager()+'<StackPanel IsEnabled="{Binding CanChangeContext}">'+supplier_actions+'</StackPanel>')+card('Thông tin nhà cung cấp',note('Chọn một dòng và bấm Xem chi tiết; bấm Sửa thông tin để thay đổi.')+supplier_form+wrap(button('Lưu nhà cung cấp','Save',True,'suppliers:manage',visible('IsEditing'))+button('Hủy chỉnh sửa','Cancel',extra=visible('IsEditing'))))+card('Thanh toán nhà cung cấp',f'<TextBlock Text="{{Binding SelectionText}}" Style="{{StaticResource WorkspaceLabel}}"/>'+note('Chọn nhà cung cấp và tải chi tiết trước khi ghi nhận thanh toán. Phiếu nhập là tùy chọn; danh sách chỉ gồm phiếu đã hoàn tất.')+payment)+card('Lịch sử thanh toán',table('Payments',[('Ngày thanh toán','PaidAt','*'),('Số tiền (đ)','Amount','*'),('Phương thức','Method','*'),('Ghi chú','Note','2*')])) )

# Organization.
storelist=table('Stores',[('Chi nhánh','Name','2*'),('Địa chỉ','Address','2*'),('Điện thoại','Phone','*'),('Hoạt động','IsActive','100')],'SelectedStore','IsEnabled="{Binding CanChangeContext}"')
storeactions=wrap(button('Xem quầy / Nhân viên','Details')+button('Thêm chi nhánh','NewStore',True,'stores:manage')+button('Đổi trạng thái','ToggleStatus',permission='stores:manage'))
storeform=wrap(''.join(field(l,p) for l,p in [('Tên chi nhánh *','StoreName'),('Địa chỉ','StoreAddress'),('Điện thoại','StorePhone'),('Múi giờ *','Timezone'),('Tiền tệ *','Currency')]),'IsEnabled="{Binding IsEditing}"')
employee_template='<ComboBox.ItemTemplate><DataTemplate><TextBlock><Run Text="{Binding Name}"/><Run Text=" — "/><Run Text="{Binding Username}"/><Run Text=" ("/><Run Text="{Binding RoleName}"/><Run Text=")"/></TextBlock></DataTemplate></ComboBox.ItemTemplate>'
view('OrganizationWorkspace',card('Danh sách chi nhánh',storelist+storeactions)+card('Tạo chi nhánh',storeform+wrap(button('Lưu chi nhánh','SaveStore',True,'stores:manage',visible('IsEditing'))+button('Hủy','Cancel',extra=visible('IsEditing'))),visible('IsEditing'))+card('Phân công quản lý',note('Chọn chi nhánh rồi bấm Xem quầy / Nhân viên. Máy chủ kiểm tra điều kiện phân công cho nhân viên được chọn.')+wrap(combo('Nhân viên được phân công','Employees','SelectedEmployee',width=528,template=employee_template)+button('Phân công quản lý','Assign',True,'stores:manage')), 'Visibility="{auth:HasPermission \'stores:manage\'}"')+card('Quầy của chi nhánh đã chọn',table('Registers',[('Tên quầy','Name','2*'),('Mã quầy','Code','*'),('Hoạt động','IsActive','*')])+wrap(field('Tên quầy *','RegisterName')+field('Mã quầy *','RegisterCode')+button('Thêm quầy','AddRegister',True,'stores:manage'))))

# Roles from the server permission catalog.
permissionlist='''<ScrollViewer MaxHeight="360" VerticalScrollBarVisibility="Auto"><ItemsControl ItemsSource="{Binding Permissions}"><ItemsControl.ItemTemplate><DataTemplate><Border BorderBrush="{StaticResource InputBorderBrush}" BorderThickness="0,0,0,1" Padding="8,12"><CheckBox IsChecked="{Binding Selected}" IsEnabled="{Binding DataContext.IsEditing, RelativeSource={RelativeSource AncestorType=ItemsControl}}"><StackPanel><TextBlock Text="{Binding Description}" TextWrapping="Wrap" FontWeight="SemiBold"/><TextBlock Text="{Binding Code}" Foreground="{StaticResource TextMutedBrush}" FontSize="12"/></StackPanel></CheckBox></Border></DataTemplate></ItemsControl.ItemTemplate></ItemsControl></ScrollViewer>'''
view('RolesWorkspace',card('Vai trò đã có',table('Roles',[('Tên vai trò','Name','*'),('Mô tả','Description','2*'),('Vai trò hệ thống','IsSystemRole','*')],'Selected','IsEnabled="{Binding CanChangeContext}"')+wrap(button('Xem quyền','Details')+button('Thêm vai trò','New',True)+button('Sửa vai trò','Edit',extra='IsEnabled="{Binding CanEditSelected}"')))+card('Thông tin vai trò',f'<TextBlock Text="{{Binding RoleHint}}" TextWrapping="Wrap" Foreground="{{StaticResource TextMutedBrush}}" Margin="0,0,0,16"/>'+wrap(field('Tên vai trò *','Name')+field('Mô tả','Description',width=528)+field('Áp dụng riêng chi nhánh hiện tại','ApplyToCurrentStore','check',width=320,extra='IsEnabled="{Binding CanChooseScope}"'),'IsEnabled="{Binding IsEditing}"')+permissionlist+wrap(button('Lưu vai trò & Quyền','Save',True,extra=visible('IsEditing'))+button('Hủy chỉnh sửa','Cancel',extra=visible('IsEditing')))))

view('EmployeeHistoryWorkspace',card('Chọn nhân viên',wrap(field('Tìm nhân viên','Search')+button('Tìm / Làm mới','Refresh'))+wrap(combo('Nhân viên','Employees','Selected',width=528,template=employee_template)+button('Xem lịch sử','View',True)))+card('Lịch sử đăng nhập',table('History',[('Thời gian','CreatedAt','*'),('Hành động','Action','*'),('Mô tả','Description','2*'),('Địa chỉ IP','IpAddress','*')])+pager()))

def sku_picker(all_skus=False):
    return card('Chọn sản phẩm và SKU',wrap(field('Tìm tên sản phẩm','Search')+button('Tìm sản phẩm','FindProducts'))+wrap(button('Trang sản phẩm trước','PreviousProducts')+f'<TextBlock Text="{{Binding ProductPageText}}" Margin="8,0,16,12" VerticalAlignment="Center"/>'+button('Trang sản phẩm sau','NextProducts'))+wrap(combo('Sản phẩm','Products','SelectedProduct',width=320)+button('Tải SKU','LoadSkus')+combo('SKU','Skus','SelectedSku',display='SkuCode',width=256)+(button('Tất cả SKU','AllSkus') if all_skus else '')), 'IsEnabled="{Binding CanChangeContext}"')

unitform=wrap(field('Tên đơn vị *','UnitName')+field('Hệ số quy đổi *','Factor')+field('Giá bán đơn vị (đ) *','UnitPrice')+button('Lưu đơn vị','SaveUnit',True,'skus:manage'))
priceform=wrap(field('Giá bán (đ) *','Price')+field('Nhóm khách (để trống: tất cả)','CustomerGroup')+field('Ngày bắt đầu *','ValidFrom','date')+field('Giờ bắt đầu HH:mm *','FromTime')+field('Ngày kết thúc (tùy chọn)','ValidTo','date')+field('Giờ kết thúc HH:mm','ToTime'))
view('SkuPoliciesWorkspace',sku_picker()+wrap(button('Tải cấu hình SKU','LoadPolicy',True,extra='IsEnabled="{Binding CanChangeContext}"')+button('Bỏ nội dung đang nhập','ClearDraft'))+card('Đơn vị quy đổi',table('Units',[('Đơn vị','UnitName','*'),('Hệ số','ConversionFactor','*'),('Giá bán (đ)','SellPrice','*')],'SelectedUnit')+wrap(button('Đơn vị mới','NewUnit',permission='skus:manage')+button('Sửa đơn vị đã chọn','EditUnit',permission='skus:manage'))+unitform)+card('Tạo bảng giá theo thời gian',f'<TextBlock Text="{{Binding Timezone, StringFormat=\'Múi giờ chi nhánh: {{0}}\'}}" Foreground="{{StaticResource TextMutedBrush}}" Margin="0,0,0,12"/>'+priceform+wrap(button('Tạo bảng giá','SavePrice',True,'skus:price_override'))+note('Danh sách dưới đây là các bảng giá máy chủ vừa xác nhận trong lần làm việc này.')+table('CreatedPrices',[('Giá bán (đ)','Price','*'),('Bắt đầu','ValidFrom','2*'),('Kết thúc','ValidTo','2*'),('Nhóm khách','CustomerGroup','*')])))

view('StockHistoryWorkspace',sku_picker(True)+card('Bộ lọc kho',wrap(field('Lô hết hạn trước ngày','ExpiryBefore','date')+combo('Loại biến động','Types','Type',value='Code')+button('Xem lô & Lịch sử','View',True))+pager())+card('Lô hàng',table('Batches',[('SKU','SkuCode','*'),('Tên sản phẩm','ProductName','2*'),('Mã lô','BatchNo','*'),('Số lượng','Qty','*'),('Hạn dùng','ExpiryDate','*'),('Ngày nhận','ReceivedAt','*')]))+card('Lịch sử biến động',table('Transactions',[('Ngày giờ','CreatedAt','*'),('SKU','SkuCode','*'),('Loại','Type','*'),('Biến động','Qty','*'),('Đơn hàng','OrderId','2*'),('Phiếu nhập','StockInVoucherId','2*'),('Ghi chú','Note','2*')])))

view('SePayWorkspace',card('Tình trạng kết nối ngân hàng',wrap(f'<TextBlock Text="{{Binding Settings.Mode, StringFormat=\'Môi trường: {{0}}\'}}" Margin="0,0,24,12"/>'+f'<TextBlock Text="{{Binding Settings.BankCode, StringFormat=\'Ngân hàng: {{0}}\'}}" Margin="0,0,24,12"/>'+f'<TextBlock Text="{{Binding Settings.AccountNo, StringFormat=\'Tài khoản: {{0}}\'}}" Margin="0,0,24,12"/>'+f'<TextBlock Text="{{Binding Settings.AccountName}}" Margin="0,0,24,12"/>')+f'<TextBlock Text="{{Binding Settings.ReconciledThrough, StringFormat=\'Đã đối soát đến (UTC): {{0}}\'}}" TextWrapping="Wrap"/>')+card('Giao dịch ngân hàng',wrap(field('Mã thanh toán / Tham chiếu','Search')+combo('Trạng thái','Statuses','Status',value='Code')+button('Tìm giao dịch','Search',True))+table('Transactions',[('Thời điểm','OccurredAt','*'),('Mã thanh toán','PaymentCode','*'),('Tham chiếu','BankReference','*'),('Số tiền (đ)','Amount','*'),('Trạng thái','Status','*'),('Lý do','Reason','2*')],'Selected')+pager()+wrap(button('Kiểm tra lại giao dịch','Retry',True,'payments:create_own')))+card('Phục hồi đối soát',note('Yêu cầu được xếp lịch trên máy chủ. Trạng thái nhận tiền chỉ thay đổi khi máy chủ kiểm tra hợp lệ.')+wrap(field('Đối soát từ ngày','RecoveryFrom','date')+button('Gửi yêu cầu đối soát','Recover',True,'config:manage_global')), 'Visibility="{auth:HasPermission \'config:manage_global\'}"'))

translationtable='''<DataGrid ItemsSource="{Binding Entries}" Style="{StaticResource WorkspaceTable}" IsReadOnly="False" MaxHeight="480"><DataGrid.Columns><DataGridTextColumn Header="Khóa nội dung" Binding="{Binding Key}" IsReadOnly="True" Width="2*"/><DataGridTextColumn Header="Bản dịch" Binding="{Binding Text, UpdateSourceTrigger=PropertyChanged}" Width="3*"/></DataGrid.Columns></DataGrid>'''
view('TranslationWorkspace',card('Ngôn ngữ và bản dịch',wrap(combo('Ngôn ngữ','Languages','Language',value='Code',extra='IsEnabled="{Binding CanChooseLanguage}"')+button('Tải bản dịch','Refresh')+button('Lưu bản dịch','Save',True,'config:manage_global'))+note('Sửa trực tiếp cột Bản dịch. Lưu nội dung đang sửa trước khi chuyển ngôn ngữ.')+translationtable)+card('Thêm khóa nội dung',wrap(field('Khóa mới *','NewKey')+field('Nội dung bản dịch','NewText',width=528)+button('Thêm vào danh sách','AddKey',True,'config:manage_global'))))

profile=wrap(''.join(f'<StackPanel Width="256" Margin="0,0,16,16"><TextBlock Text="{l}" Style="{{StaticResource WorkspaceLabel}}"/><TextBlock Text="{{Binding Profile.{p}}}" TextWrapping="Wrap" FontSize="15"/></StackPanel>' for l,p in [('Họ tên','Name'),('Tên đăng nhập','Username'),('Vai trò','RoleName'),('Chi nhánh','StoreName')]))
passwordform=wrap(field('Mật khẩu hiện tại *','OldPassword','password')+field('Mật khẩu mới *','NewPassword','password')+field('Xác nhận mật khẩu mới *','ConfirmPassword','password')+button('Đổi mật khẩu','ChangePassword',True))
pinform=wrap(field('PIN hiện tại (6 số) *','OldPin','password')+field('PIN mới (6 số) *','NewPin','password')+field('Xác nhận PIN mới *','ConfirmPin','password')+button('Đổi PIN','ChangePin',True))
view('AccountWorkspace',card('Thông tin tài khoản',profile)+note('Sau khi đổi mật khẩu hoặc PIN thành công, ứng dụng sẽ yêu cầu đăng nhập lại bằng thông tin mới.')+card('Đổi mật khẩu',passwordform)+card('Đổi PIN',pinform))

view('VouchersWorkspace',card('Danh sách mã đã phát hành',wrap(field('Tìm mã voucher','Search')+combo('Trạng thái','Statuses','Status',value='Code')+button('Tìm voucher','Search'))+table('Vouchers',[('Mã voucher','Code','*'),('Khuyến mãi','PromotionName','2*'),('Đã dùng','UsedCount','*'),('Tổng lượt','MaxUses','*'),('Lượt/Khách','PerCustomerLimit','*'),('Hết hạn','ExpiresAt','*'),('Hoạt động','IsActive','*')],'Selected','IsEnabled="{Binding CanChangeContext}"')+pager()+wrap(button('Sửa / Khóa mã','Edit',True,'vouchers:manage')+button('Xóa mã','Delete',permission='vouchers:manage')))+card('Chỉnh sửa voucher',wrap(field('Tổng số lượt dùng *','MaxUses')+field('Số lượt mỗi khách *','PerCustomerLimit')+field('Ngày hết hạn (tùy chọn)','ExpiresAt','date')+field('Giờ hết hạn HH:mm','ExpiryTime')+field('Cho phép sử dụng mã','Active','check'))+wrap(button('Lưu thay đổi','Save',True,'vouchers:manage')+button('Hủy chỉnh sửa','Cancel')),visible('IsEditing')))

view('OrderManagementWorkspace',card('Bộ lọc đơn hàng',wrap(combo('Trạng thái','Statuses','Status',value='Code')+field('Từ ngày','From','date')+field('Đến ngày','To','date')+button('Tìm đơn','Search',True)))+card('Danh sách đơn',table('Orders',[('Mã đơn','Id','2*'),('Thời điểm tạo','CreatedAt','*'),('Khách hàng','CustomerName','*'),('SĐT','CustomerPhone','*'),('Trạng thái','Status','*'),('Tổng tiền (đ)','GrandTotal','*')],'Selected')+pager()+wrap(button('Xem chi tiết đơn','Details',True)))+card('Chi tiết thanh toán',wrap(f'<TextBlock Text="{{Binding Detail.Status, StringFormat=\'Trạng thái: {{0}}\'}}" Margin="0,0,24,12"/>'+f'<TextBlock Text="{{Binding PaidAmount, StringFormat=\'Đã thu: {{0:N0}} đ\'}}" Margin="0,0,24,12"/>'+f'<TextBlock Text="{{Binding RemainingAmount, StringFormat=\'Còn phải thu: {{0:N0}} đ\'}}" Margin="0,0,24,12"/>')+table('Detail.Items',[('Sản phẩm','ProductName','2*'),('SKU','SkuCode','*'),('SL','Qty','*'),('Đơn giá','UnitPrice','*'),('Thành tiền','LineTotal','*')])+table('Detail.Payments',[('Phương thức','Method','*'),('Số tiền','Amount','*'),('Tiền thừa','ChangeAmount','*'),('Trạng thái','Status','*'),('Tham chiếu','TransactionRef','2*')]))+card('Hủy đơn chưa thu tiền',note('Chỉ thực hiện trên đơn chưa nhận khoản thanh toán thành công và có quyền hủy. Đơn đã thu tiền cần quy trình xử lý riêng.')+wrap(field('Lý do hủy *','CancelReason',width=528)+button('Xác nhận hủy đơn','CancelOrder',extra='IsEnabled="{Binding CanCancelSelected}"'))))

reports_filter=wrap(combo('Loại báo cáo','ReportTypes','ReportType',value='Code'), visible('ShowTypeSelector'))+wrap(field('Từ ngày','From','date')+field('Đến ngày','To','date'), visible('UsesDateRange'))
reports_filter+=wrap(combo('Nhân viên (để trống: tất cả)','Employees','Employee',template=employee_template)+button('Tất cả nhân viên','ClearEmployee'),visible('IsRevenue'))
reports_filter+=wrap(combo('Danh mục (để trống: tất cả)','Categories','Category')+button('Tất cả danh mục','ClearCategory'),visible('IsInventory'))
reports_filter+=wrap(field('Số sản phẩm bán chạy (1–100)','Limit'),visible('IsTopSelling'))
reports_filter+=wrap(field('Số ngày không bán','Days'),visible('IsSlowMoving'))
reports_filter+=wrap(button('Tải thêm ca trong kỳ','FindShifts')+button('Làm lại danh sách ca','ResetShifts')+combo('Ca làm việc','Shifts','Shift',width=640),visible('IsShift'))
reports_filter+=wrap(button('Xem báo cáo','View',True)+button('Xuất Excel','Export',permission='reports:export'))
report_tables=card('Doanh thu theo kỳ',table('Revenue',[('Kỳ','Period','*'),('Doanh thu','Revenue','*'),('Giảm giá','Discount','*'),('Thuế','Tax','*'),('Thuần','NetRevenue','*'),('Số đơn','OrderCount','*')]),visible('IsRevenue'))
report_tables+=card('Tồn kho theo danh mục',table('Inventory',[('SKU','SkuCode','*'),('Sản phẩm','ProductName','2*'),('Danh mục','CategoryName','*'),('Tồn','QtyOnHand','*'),('Giá vốn','CostPrice','*'),('Giá trị tồn','StockValue','*')]),visible('IsInventory'))
report_tables+=card('Sản phẩm bán chạy',table('TopSelling',[('SKU','SkuCode','*'),('Sản phẩm','ProductName','2*'),('Số lượng bán','QuantitySold','*'),('Doanh thu','TotalRevenue','*')]),visible('IsTopSelling'))
report_tables+=card('Sản phẩm chậm luân chuyển',table('SlowMoving',[('SKU','SkuCode','*'),('Sản phẩm','ProductName','2*'),('Tồn','QtyOnHand','*'),('Số ngày không bán','DaysWithoutSale','*'),('Lần bán gần nhất','LastSoldAt','*')]),visible('IsSlowMoving'))
shiftstats=wrap(''.join(f'<TextBlock Text="{{Binding ShiftSummary.{p}, StringFormat=\'{l}: {{0:N0}} đ\'}}" Margin="0,0,24,12"/>' for l,p in [('Đầu ca','OpeningCash'),('Thu mặt','TotalCashSales'),('Thu thẻ','TotalCardSales'),('Thu QR','TotalQrSales'),('Thực đếm','ActualCash'),('Chênh lệch','Difference')]))
report_tables+=card('Tổng kết ca và các đơn trong ca',shiftstats+table('ShiftOrders',[('Đơn hàng','Id','2*'),('Khách','CustomerName','*'),('Trạng thái','Status','*'),('Tổng tiền','GrandTotal','*'),('Ngày tạo','CreatedAt','*')]),visible('IsShift'))
view('AdvancedReportsWorkspace',card('Chọn báo cáo và bộ lọc',reports_filter)+f'<TextBlock Text="{{Binding Summary}}" TextWrapping="Wrap" FontSize="16" FontWeight="SemiBold" Foreground="{{StaticResource TextPrimaryBrush}}" Margin="0,0,0,16"/>'+report_tables)


print('Generated the 12 inline API forms.')
