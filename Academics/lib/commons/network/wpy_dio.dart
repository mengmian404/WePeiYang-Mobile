import 'package:dio/dio.dart';
export 'package:dio/dio.dart';
typedef OnSuccess = void Function();
typedef OnResult<T> = void Function(T data);
typedef OnFailure = void Function(DioException e);
class WpyDioException extends DioException {
 @override final String error;
 WpyDioException({required this.error,String path='unknown'}):super(requestOptions:RequestOptions(path:path));
}
