import 'package:dio/dio.dart';
import 'package:we_pei_yang_flutter/commons/preferences/common_prefs.dart';
import 'package:we_pei_yang_flutter/commons/util/toast_provider.dart';
import 'package:we_pei_yang_flutter/schedule/model/course.dart';
final customCourseDio=Dio(BaseOptions(baseUrl:'https://activity.twt.edu.cn/',followRedirects:false,connectTimeout:const Duration(seconds:12)));
class CustomCourseService {
  static Future<Course?> getClassBySerial(String serial) async {
    try {
      var response = await customCourseDio
          .get('/customClassTable/{Serial}?serial=${serial}');
      var data = response.data['result'];
      if (data == null) {
        ToastProvider.error('查找不到此课程');
        return null;
      }
      var name = data['class_name'];
      var credit = data['credit'];
      var weeks = data['total_start_end_week'];
      var teacherList = [data['all_teacher'].toString()];
      var arrangeList = <Arrange>[];
      for (Map<String, dynamic> json in data['detailList']) {
        if (json['which_weekday'] == '' ||
            json['which_week'] == '' ||
            json['class_order'] == '') {
          ToastProvider.error('$name: 该课程无法显示在课表上');
          return null;
        }
        var arrange = Arrange.empty()
          ..location = json['classroom']
          ..weekday = _str2WeekDay(json['which_weekday'])
          ..weekList = _weekStr2List(json['which_week'])
          ..unitList = _unitStr2List(json['class_order'])
          ..teacherList = [json['this_class_teacher']];
        arrangeList.add(arrange);
      }
      return Course.custom(name, credit, weeks, teacherList, arrangeList);
    } catch (e) {
      ToastProvider.error('导入课程失败，请重试');
      return null;
    }
  }

}
// 几种格式：
// 11
// [1-5]
// [11-13]单
// [10-14]双
List<int> _weekStr2List(String str) {
  if (!str.contains('[')) return [int.parse(str)];
  int step = 1;
  if (str.contains('单') || str.contains('双')) step += 1;
  List<String> startEnd = str.substring(1, str.length - step).split('-');
  var result = <int>[];
  for (int i = int.parse(startEnd[0]); i <= int.parse(startEnd[1]); i += step) {
    result.add(i);
  }
  return result;
}

String _weekList2Str(List<int> list) {
  if (list.length == 1) return list.first.toString();
  bool hasOdd = list.any((e) => e.isOdd);
  bool hasEven = list.any((e) => e.isEven);
  var suffix = '';
  if (hasOdd && !hasEven) suffix = '单';
  if (hasEven && !hasOdd) suffix = '双';
  return '[${list.first}-${list.last}]$suffix';
}

List<int> _unitStr2List(String str) =>
    [int.parse(str.split('-')[0]), int.parse(str.split('-')[1])];

String _unitList2Str(List<int> list) => '${list.first}-${list.last}';

int _str2WeekDay(String weekDayStr) => _weekDays.indexOf(weekDayStr);

String _weekDay2Str(int weekDay) => _weekDays[weekDay];

const _weekDays = [
  '',
  '星期一',
  '星期二',
  '星期三',
  '星期四',
  '星期五',
  '星期六',
  '星期日',
];
