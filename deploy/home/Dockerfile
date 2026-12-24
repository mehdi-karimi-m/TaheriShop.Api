FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY publish/ ./
RUN sed -i 's|<body>|<body><aside dir="rtl" style="padding:10px;text-align:center;background:#fff3cd;color:#5d4700;font:14px sans-serif">محیط آزمایشی شبکه خانگی؛ اطلاعات این محیط با سایت اصلی همگام نیست.</aside>|' wwwroot/panel/index.html
USER $APP_UID
EXPOSE 8443
ENTRYPOINT ["dotnet", "TaheriShop.WebApi.dll"]
