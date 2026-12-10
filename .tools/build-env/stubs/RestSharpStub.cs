// Compile-time stand-ins for RestSharp 106, used only to build a local reference assembly
// of the game's open source code. Never shipped with the mod.
using System;
using System.Net;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
namespace RestSharp
{
    public enum Method { GET, POST, PUT, DELETE, HEAD, OPTIONS, PATCH, MERGE, COPY }
    public enum ParameterType { Cookie, GetOrPost, UrlSegment, HttpHeader, RequestBody, QueryString, QueryStringWithoutEncode }
    public enum DataFormat { Json, Xml, None }
    public interface IRestRequest { }
    public interface IRestResponse
    {
        string Content { get; }
        HttpStatusCode StatusCode { get; }
        string StatusDescription { get; }
        Exception ErrorException { get; }
        string ErrorMessage { get; }
        byte[] RawBytes { get; }
        ResponseStatus ResponseStatus { get; }
        bool IsSuccessful { get; }
    }
    public enum ResponseStatus { None, Completed, Error, TimedOut, Aborted }
    public class RestResponse : IRestResponse
    {
        public string Content { get; set; }
        public HttpStatusCode StatusCode { get; set; }
        public string StatusDescription { get; set; }
        public Exception ErrorException { get; set; }
        public string ErrorMessage { get; set; }
        public byte[] RawBytes { get; set; }
        public ResponseStatus ResponseStatus { get; set; }
        public bool IsSuccessful { get; set; }
    }
    public class RestRequest : IRestRequest
    {
        public RestRequest() { }
        public RestRequest(string resource, Method method = Method.GET) { }
        public RestRequest(string resource, Method method, DataFormat dataFormat) { }
        public int Timeout { get; set; }
        public IRestRequest AddParameter(string name, object value) => this;
        public IRestRequest AddParameter(string name, object value, ParameterType type) => this;
        public IRestRequest AddHeader(string name, string value) => this;
        public IRestRequest AddQueryParameter(string name, string value) => this;
        public IRestRequest AddFile(string name, byte[] bytes, string fileName, string contentType = null) => this;
        public IRestRequest AddJsonBody(object obj) => this;
    }
    public class RestClient
    {
        public RestClient() { }
        public RestClient(string baseUrl) { }
        public RestClient(Uri baseUrl) { }
        public int Timeout { get; set; }
        public string UserAgent { get; set; }
        public System.Net.Cache.RequestCachePolicy CachePolicy { get; set; }
        public void AddDefaultHeader(string name, string value) { }
        public IRestResponse Execute(IRestRequest request) => new RestResponse();
        public IRestResponse Execute(IRestRequest request, Method method) => new RestResponse();
        public Task<IRestResponse> ExecuteAsync(IRestRequest request, CancellationToken token = default) => Task.FromResult<IRestResponse>(new RestResponse());
        public Task<IRestResponse> ExecuteAsync(IRestRequest request, Method method, CancellationToken token = default) => Task.FromResult<IRestResponse>(new RestResponse());
        public Task<IRestResponse> ExecuteGetAsync(IRestRequest request, CancellationToken token = default) => Task.FromResult<IRestResponse>(new RestResponse());
        public byte[] DownloadData(IRestRequest request) => Array.Empty<byte>();
    }
}
namespace RestSharp.Extensions
{
    public static class ReflectionExtensions
    {
        public static T GetAttribute<T>(this MemberInfo prop) where T : Attribute => Attribute.GetCustomAttribute(prop, typeof(T)) as T;
        public static T GetAttribute<T>(this Type type) where T : Attribute => Attribute.GetCustomAttribute(type, typeof(T)) as T;
    }
}
