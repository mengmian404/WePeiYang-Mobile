// SPDX-License-Identifier: GPL-3.0
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_screenutil/flutter_screenutil.dart';
import 'package:provider/provider.dart';
import 'auth/auth_router.dart';
import 'demo.dart';
import 'commons/preferences/common_prefs.dart';
import 'commons/network/classes_service.dart';
import 'commons/themes/wpy_theme.dart';
import 'commons/themes/template/wpy_theme_data.dart';
import 'commons/util/toast_provider.dart';
import 'gpa/gpa_router.dart';
import 'gpa/model/gpa_notifier.dart';
import 'schedule/model/course_provider.dart';
import 'schedule/model/exam_provider.dart';
import 'schedule/schedule_providers.dart';
import 'schedule/schedule_router.dart';

Future<void> main() async {
  WidgetsFlutterBinding.ensureInitialized();
  try {
    await loadPrefs();
    if (values['demo'] == true) example();
    final route = await native.invokeMethod<String>('route');
    runApp(WePeiYangApp(route ?? 'sync'));
  } catch (_) {
    ToastProvider.error('未能打开本机教务数据，请重新登录。');
    SystemNavigator.pop();
  }
}

class WePeiYangApp extends StatelessWidget {
  final String entry;
  WePeiYangApp(this.entry);
  static final navigatorState = GlobalKey<NavigatorState>();
  @override
  Widget build(BuildContext context) => ScreenUtilInit(
    designSize: const Size(393, 852),
    minTextAdapt: true,
    builder: (_, child) => WpyTheme(
      themeData: WpyThemeData.brightThemeList.first,
      child: MultiProvider(
        providers: [
          ...scheduleProviders,
          ChangeNotifierProvider(create: (_) => GPANotifier()),
        ],
        child: MaterialApp(
          debugShowCheckedModeBanner: false,
          navigatorKey: navigatorState,
          theme: ThemeData(
            colorScheme: ColorScheme.fromSeed(
              seedColor: const Color(0xff357fd5),
              primary: const Color(0xff327fd9),
            ),
            scaffoldBackgroundColor: Colors.white,
            appBarTheme: const AppBarTheme(backgroundColor: Colors.white),
          ),
          home: Landing(entry),
          onGenerateRoute: (s) {
            final route = {
              ...ScheduleRouter.routers,
              ...GPARouter.routers,
            }[s.name];
            return MaterialPageRoute(
              settings: s,
              builder: (_) => s.name == AuthRouter.tjuBind
                  ? Connect()
                  : route!(s.arguments),
            );
          },
        ),
      ),
    ),
  );
}

class Landing extends StatefulWidget {
  final String entry;
  Landing(this.entry);
  @override
  State<Landing> createState() => _Landing();
}

class _Landing extends State<Landing> {
  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addPostFrameCallback((_) => start());
  }

  Future<void> start() async {
    if (!mounted) return;
    final nav = Navigator.of(context);
    context.read<CourseProvider>()
      ..readPref()
      ..quietResetWeek();
    context.read<GPANotifier>().readPref();
    context.read<ExamProvider>().readPref();
    if (widget.entry == 'sync') {
      await nav.pushNamed(AuthRouter.tjuBind);
    } else {
      final bound = CommonPreferences.isBindTju.value;
      final route = {
        'schedule': ScheduleRouter.course,
        'grades': GPARouter.gpa,
        'exams': ScheduleRouter.exam,
      }[widget.entry]!;
      if (!bound) {
        await nav.pushNamed(AuthRouter.tjuBind);
      }
      if (!mounted) return;
      if (CommonPreferences.isBindTju.value) {
        if (bound &&
            DateTime.now().millisecondsSinceEpoch - (values['last'] ?? 0) >
                14400000 &&
            values['remember'] != false) {
          ClassesService.getClasses(context, silent: true).catchError((_) {
            ToastProvider.error('暂用上次数据，请点刷新重新认证');
          });
        }
        await nav.pushNamed(route);
      }
    }
    await SystemNavigator.pop();
  }

  @override
  Widget build(BuildContext context) =>
      const Scaffold(body: Center(child: CircularProgressIndicator()));
}

class Connect extends StatefulWidget {
  @override
  State<Connect> createState() => _Connect();
}

class _Connect extends State<Connect> {
  bool busy = false;
  String error = '';
  Future<void> sync({bool force = false}) async {
    setState(() {
      busy = true;
      error = '';
    });
    try {
      await ClassesService.getClasses(context, force: force);
      if (mounted) Navigator.pop(context);
    } catch (_) {
      if (mounted)
        setState(() {
          busy = false;
          error = '认证未完成，请检查校园网或 VPN 后重试。';
        });
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('教务同步')),
    body: ListView(
      padding: const EdgeInsets.all(24),
      children: [
        const Icon(Icons.school_rounded, color: Color(0xff357fd5), size: 68),
        const SizedBox(height: 16),
        const Text(
          '课表 · GPA · 考试安排',
          textAlign: TextAlign.center,
          style: TextStyle(fontSize: 23, fontWeight: FontWeight.bold),
        ),
        if (values['demo'] == true) ...[
          const Padding(
            padding: EdgeInsets.symmetric(vertical: 20),
            child: Text(
              '当前为离线示例，仅展示虚构数据。登录天外天账号后，可在此通过天津大学统一认证同步教务数据。',
              style: TextStyle(height: 1.7),
            ),
          ),
          FilledButton(
            onPressed: () => Navigator.pop(context),
            child: const Text('返回校园首页'),
          ),
        ] else ...[
          const Padding(
            padding: EdgeInsets.symmetric(vertical: 19),
            child: Text(
              '在天津大学统一认证页面登录本人账号。请连接校园网或学校 VPN，教务密码不会保存到独立版。',
              style: TextStyle(height: 1.7),
            ),
          ),
          if (values['last'] is int)
            Text(
              '上次完整同步  ${DateTime.fromMillisecondsSinceEpoch(values['last']).toString().substring(0, 16)}',
            ),
          SwitchListTile(
            contentPadding: EdgeInsets.zero,
            title: const Text('记住教务登录'),
            subtitle: const Text('会话有效时自动同步'),
            value: values['remember'] != false,
            onChanged: busy
                ? null
                : (b) async {
                    setState(() => values['remember'] = b);
                    await CommonPreferences.isBindTju.persist();
                    if (!b) await native.invokeMethod('forget');
                  },
          ),
          if (error.isNotEmpty)
            Text(error, style: const TextStyle(color: Colors.red)),
          const SizedBox(height: 16),
          FilledButton(
            onPressed: busy ? null : () => sync(),
            child: Text(busy ? '正在同步…' : '登录并同步'),
          ),
          if (CommonPreferences.isBindTju.value)
            TextButton(
              onPressed: busy ? null : () => sync(force: true),
              child: const Text('重新认证'),
            ),
          if (CommonPreferences.isBindTju.value)
            TextButton(
              onPressed: busy
                  ? null
                  : () async {
                      final ok = await showDialog<bool>(
                        context: context,
                        builder: (ctx) => AlertDialog(
                          title: const Text('解除教务绑定？'),
                          content: const Text('将清除此账号在本机的教务会话、同步数据和自定义课程。'),
                          actions: [
                            TextButton(
                              onPressed: () => Navigator.pop(ctx, false),
                              child: const Text('取消'),
                            ),
                            TextButton(
                              onPressed: () => Navigator.pop(ctx, true),
                              child: const Text('确认清除'),
                            ),
                          ],
                        ),
                      );
                      if (ok != true || !mounted) return;
                      setState(() => busy = true);
                      await native.invokeMethod('forget');
                      values.clear();
                      await CommonPreferences.isBindTju.persist();
                      SystemNavigator.pop();
                    },
              child: const Text('解除绑定并清除本机教务数据'),
            ),
        ],
      ],
    ),
  );
}
