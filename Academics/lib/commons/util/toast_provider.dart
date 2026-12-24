import '../preferences/common_prefs.dart';
class ToastProvider {
 static void running(String text){native.invokeMethod('toast',text);}
 static void success(String text)=>running(text);
 static void error(String text)=>running(text.length>80?'教务同步失败，请检查校园网或重新认证。':text);
}
