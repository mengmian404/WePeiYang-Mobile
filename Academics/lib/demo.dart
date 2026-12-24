import 'dart:convert';
import 'commons/preferences/common_prefs.dart';
import 'schedule/model/course.dart';
import 'schedule/model/exam.dart';
import 'gpa/model/gpa_model.dart';

void example() {
  final today = DateTime.now();
  final first = DateTime(
    today.year,
    today.month,
    today.day,
  ).subtract(Duration(days: today.weekday - 1 + 7 * 5));
  const names = ['大学物理', '高等数学', '线性代数', '大学英语', '计算机基础', '中国建筑史'];
  final subjects = <Course>[];
  for (int i = 0; i < names.length; i++) {
    final name = names[i];
    final time = Arrange.empty()
      ..name = name
      ..location = '45-B20${i + 1}'
      ..weekday = i % 5 + 1
      ..weekList = List.generate(16, (i) => i + 1)
      ..unitList = [1 + (i % 3) * 2, 2 + (i % 3) * 2]
      ..teacherList = ['示例老师'];
    subjects.add(
      Course.spider(
        name,
        '${1001 + i}',
        '${2001 + i}',
        '2.0',
        '北洋园',
        '1-16',
        ['示例老师'],
        [time],
      ),
    );
  }
  final terms = List.generate(
    2,
    (i) => GPAStat(
      '${i + 1}H25',
      85.0 + i,
      3.4 + i * .1,
      12.0,
      List.generate(6, (j) {
        final grade = 75 + j * 4 + i;
        return GPACourse(
          '2025-2026 ${i + 1}',
          names[j],
          '必修',
          grade.toDouble(),
          '$grade',
          2.0,
          3.0 + j * .16 + i * .1,
        );
      }),
    ),
  );
  final exams = List.generate(
    3,
    (i) => Exam(
      '${1001 + i}',
      names[i],
      '期末考试',
      today.add(Duration(days: i * 2 + 5)).toIso8601String().split('T')[0],
      '09:00-11:00',
      '45-B201',
      '${i + 1}',
      '正常',
      '',
    ),
  );
  values.addAll({
    'isBindTju': true,
    'tjuuname': '离线示例',
    'lakeNickname': '离线示例',
    'remember': false,
    'termStart': first.millisecondsSinceEpoch ~/ 1000,
    'termName': '示例学期',
    'courseData': jsonEncode(CourseTable(subjects, [])),
    'examData': jsonEncode(ExamTable(exams)),
    'gpaData': jsonEncode(GPABean(Total(85.5, 3.45, 24.0), terms)),
  });
}
