// SPDX-License-Identifier: GPL-3.0
// Keep official identity, term resolution and provider refresh flow.
// Use an isolated school login instead of accepting a school password.
import 'dart:async';
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';
import '../../gpa/model/gpa_notifier.dart';
import '../../schedule/model/course_provider.dart';
import '../../schedule/model/exam_provider.dart';
import '../../schedule/network/experiment_service.dart';
import '../extension/extensions.dart';
import '../preferences/common_prefs.dart';
import '../util/toast_provider.dart';
import 'wpy_dio.dart';

class ClassesService {
  static bool isMaster = false, hasMinor = false, _inProgress = false;
  static String semesterId = '';
  static final spiderDio =
      Dio(
          BaseOptions(
            connectTimeout: const Duration(seconds: 12),
            receiveTimeout: const Duration(seconds: 20),
            followRedirects: false,
            contentType: Headers.formUrlEncodedContentType,
          ),
        )
        ..interceptors.add(
          InterceptorsWrapper(
            onRequest: (o, h) {
              if (o.uri.origin != 'https://classes.tju.edu.cn' ||
                  !o.uri.path.startsWith('/eams/')) {
                h.reject(WpyDioException(error: '请重新登录教务系统'));
                return;
              }
              o.followRedirects = false;
              h.next(o);
            },
          ),
        );
  static Future<void> interactive(BuildContext context) async {
    try {
      await getClasses(context, force: true);
    } catch (_) {
      ToastProvider.error('未完成同步，请检查校园网或重新认证');
    }
  }

  static Future<void> getClasses(
    BuildContext context, {
    String? code,
    bool force = false,
    bool silent = false,
  }) async {
    if (values['demo'] == true) {
      ToastProvider.error('离线示例不连接教务系统');
      return;
    }
    if (_inProgress) return;
    _inProgress = true;
    try {
      final gpaProvider = context.read<GPANotifier>();
      final courseProvider = context.read<CourseProvider>();
      final examProvider = context.read<ExamProvider>();
      final cookie = await native.invokeMethod<String>(
        'connect',
        force
            ? 'force'
            : silent
            ? 'auto'
            : 'connect',
      );
      if (cookie == null || cookie.isEmpty)
        throw WpyDioException(error: '请登录教务系统');
      spiderDio.options.headers['Cookie'] = cookie;
      await _getIdentity();
      final monday = await native.invokeMethod<String>('semester');
      final date = DateTime.tryParse(monday ?? '');
      if (date != null) {
        final start = date.millisecondsSinceEpoch ~/ 1000;
        if (CommonPreferences.termStart.value != start) {
          CommonPreferences.termStart.value = start;
          courseProvider.quietResetWeek();
        }
        CommonPreferences.termName.value = _currentSemester;
      } else if (CommonPreferences.termName.value != _currentSemester) {
        throw WpyDioException(error: '未获取到本学期开学日期');
      }
      CommonPreferences.isBindTju.value = true;
      CommonPreferences.tjuuname.value = '已认证';
      final failed = <String>[];
      Future<void> refresh(
        String name,
        void Function(VoidCallback, OnFailure) fetch,
      ) async {
        final done = Completer<bool>();
        try {
          fetch(() => done.complete(true), (_) => done.complete(false));
          if (!await done.future.timeout(const Duration(seconds: 60)))
            failed.add(name);
        } catch (_) {
          failed.add(name);
        }
      }

      await refresh(
        'GPA',
        (ok, no) => gpaProvider.refreshGPA(onSuccess: ok, onFailure: no),
      );
      await refresh(
        '课表',
        (ok, no) => courseProvider.refreshCourse(onSuccess: ok, onFailure: no),
      );
      await refresh(
        '考试',
        (ok, no) => examProvider.refreshExam(onSuccess: ok, onFailure: no),
      );
      if (!failed.contains('课表') && CommonPreferences.isShowExperiment.value) {
        try {
          await ExperimentService.refreshExperiment(courseProvider);
        } catch (_) {
          failed.add('实验');
        }
      }
      if (failed.length >= 3 &&
          CommonPreferences.courseData.value.isEmpty &&
          CommonPreferences.gpaData.value.isEmpty &&
          CommonPreferences.examData.value.isEmpty) {
        CommonPreferences.isBindTju.value = false;
        throw WpyDioException(error: '同步失败，请检查校园网或重新认证');
      }
      if (failed.isEmpty) {
        values['last'] = DateTime.now().millisecondsSinceEpoch;
        await CommonPreferences.isBindTju.persist();
        if (!silent) ToastProvider.success('已刷新课表、GPA 和考试安排');
      } else {
        ToastProvider.error('${failed.join('、')}未更新，请重试');
      }
    } finally {
      _inProgress = false;
    }
  }

  static Future<void> _getIdentity() async {
    // 重新确认学期，不沿用之前登录留下的编号
    semesterId = '';
    late Response<dynamic> ret;
    bool redirect = false;
    String url = 'https://classes.tju.edu.cn/eams/dataQuery.action';
    for (int hops = 0; hops < 4; hops++) {
      if (!redirect) {
        ret = await spiderDio.post(
          url,
          data: {'entityId': ''},
          options: Options(
            contentType: Headers.formUrlEncodedContentType,
            validateStatus: (status) => status! < 400,
            followRedirects: false,
          ),
        );
      } else {
        ret = await spiderDio.get(
          url,
          options: Options(
            validateStatus: (status) => status! < 400,
            followRedirects: false,
          ),
        );
      }

      if ((ret.statusCode ?? 0) == 302) {
        url = Uri.parse(url).resolve(ret.headers.value('location')!).toString();
        redirect = true;
      } else {
        redirect = false;
        break;
      }
    }
    ret = await spiderDio.post(
      url,
      data: {'entityId': ''},
      options: Options(contentType: Headers.formUrlEncodedContentType),
    );

    isMaster = ret.data.toString().contains(' 研究');
    hasMinor = ret.data.toString().contains('辅修');

    ret = await spiderDio.post(
      'https://classes.tju.edu.cn/eams/dataQuery.action',
      data: {"dataType": "semesterCalendar"},
      options: Options(contentType: Headers.formUrlEncodedContentType),
    );
    final allSemester = ret.data.toString().findArrays(
      "id:([0-9]+),schoolYear:\"([0-9]+)-([0-9]+)\",name:\"(1|2)\"",
    );

    final currentSemester = _currentSemester;
    for (var arr in allSemester) {
      if ("${arr[1]}-${arr[2]} ${arr[3]}" == currentSemester) {
        semesterId = arr[0];
        break;
      }
    }
    if (semesterId.isEmpty) {
      throw WpyDioException(error: '未找到当前学期（$currentSemester），课表未更新');
    }
  }

  static String get _currentSemester {
    final date = DateTime.now();
    final year = date.year;
    final month = date.month;
    if (month > 7)
      return "${year}-${year + 1} 1";
    else if (month < 2)
      return "${year - 1}-${year} 1";
    else
      return "${year - 1}-${year} 2";
  }
}
