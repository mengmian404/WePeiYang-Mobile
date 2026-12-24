import 'package:flutter/material.dart';
import '../../../commons/network/classes_service.dart';
class TjuRebindDialog extends StatelessWidget {
 @override Widget build(BuildContext context)=>AlertDialog(title:const Text('教务同步未完成'),content:const Text('请确认已连校园网或学校 VPN。若登录已过期，请重新认证。'),actions:[
 TextButton(onPressed:()=>Navigator.pop(context),child:const Text('取消')),
 TextButton(onPressed:(){ClassesService.interactive(context);Navigator.pop(context);},child:const Text('重新认证'))]);
}
