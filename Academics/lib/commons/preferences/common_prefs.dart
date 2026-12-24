import 'dart:convert';
import 'package:flutter/services.dart';

const native = MethodChannel('io.github.mengmian404/academics');
final values = <String, dynamic>{};
Future<void> loadPrefs() async {
  values.addAll(jsonDecode(await native.invokeMethod<String>('read') ?? '{}'));
}

class Pref<T> {
  final String key;
  final T initial;
  Pref(this.key, this.initial);
  T get value => values[key] is T ? values[key] as T : initial;
  set value(T v) {
    values[key] = v;
    persist();
  }

  void clear() {
    values.remove(key);
    persist();
  }

  Future<void> persist() =>
      native.invokeMethod<void>('write', jsonEncode(values));
}

class _Settings {
  Future<bool> setString(String key, String v) async {
    values[key] = v;
    await native.invokeMethod('write', jsonEncode(values));
    return true;
  }
}

class CommonPreferences {
  static final sharedPref = _Settings();
  static final courseAppBarShrink = Pref('courseAppBarShrink', false);
  static final courseData = Pref('courseData', "");
  static final customUpdatedAt = Pref('customUpdatedAt', 0);
  static final dayNumber = Pref('dayNumber', 7);
  static final examData = Pref('examData', "");
  static final firstClassesDialog = Pref('firstClassesDialog', false);
  static final gpaData = Pref('gpaData', "");
  static final hideExam = Pref('hideExam', false);
  static final hideGPA = Pref('hideGPA', false);
  static final includeCustomCourseHours = Pref(
    'includeCustomCourseHours',
    false,
  );
  static final isBindTju = Pref('isBindTju', false);
  static final isShowExperiment = Pref('isShowExperiment', true);
  static final lakeNickname = Pref('lakeNickname', "");
  static final nightMode = Pref('nightMode', true);
  static final scheduleDayOverrides = Pref('scheduleDayOverrides', "{}");
  static final termName = Pref('termName', "");
  static final termStart = Pref('termStart', 0);
  static final tjuuname = Pref('tjuuname', "");
  static final useClassesBackend = Pref('useClassesBackend', false);
  static final appThemeId = Pref('appThemeId', "light");
  static final appDarkThemeId = Pref('appDarkThemeId', "dark");
  static final autoDarkTheme = Pref('autoDarkTheme', false);
  static final usingDarkTheme = Pref('usingDarkTheme', 0);
}
