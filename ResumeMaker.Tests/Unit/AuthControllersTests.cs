using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Resume_Maker.Controllers;
using ResumeMaker.Application.DTOs;
using ResumeMaker.Application.DTOs.Request;
using ResumeMaker.Application.DTOs.Responses;
using ResumeMaker.Application.Interfaces.Services;
using System.Security.Claims;
using Xunit;

namespace ResumeMaker.Tests.Unit;

public class AuthControllersTests
{
    [Fact]
    public void LandingController_WhenServiceIsNull_ThrowsArgumentNullException()
    {
        // Arrange & Act & Assert
        Assert.Throws<ArgumentNullException>(() => new LandingController(null!));
    }

    [Fact]
    public async Task AdminAuthController_Login_ReturnsOkOnSuccessAndUnauthorizedOnFailure()
    {
        // Arrange
        var authServiceMock = new Mock<IAdminAuthService>();
        var controller = new AdminAuthController(authServiceMock.Object);
        var validRequest = new AdminLoginRequest("admin@resumebuilder.app", "Admin123!");
        var expectedResponse = new AdminLoginResponse(
            "access-jwt",
            "refresh-token",
            new AdminUserDto(Guid.NewGuid(), "admin@resumebuilder.app", "Admin"));

        authServiceMock
            .Setup(s => s.LoginAsync(validRequest, It.IsAny<CancellationToken>()))
            .ReturnsAsync((expectedResponse, null));

        var invalidRequest = new AdminLoginRequest("admin@resumebuilder.app", "wrong");
        authServiceMock
            .Setup(s => s.LoginAsync(invalidRequest, It.IsAny<CancellationToken>()))
            .ReturnsAsync((null, "Невірний email або пароль."));

        // Act
        var okResult = await controller.Login(validRequest, CancellationToken.None);
        var unauthorizedResult = await controller.Login(invalidRequest, CancellationToken.None);

        // Assert
        var ok = Assert.IsType<OkObjectResult>(okResult);
        Assert.Equal(expectedResponse, ok.Value);
        Assert.IsType<UnauthorizedObjectResult>(unauthorizedResult);
    }

    [Fact]
    public async Task TelegramAuthController_InitGetStatusVerifyAndRefresh_ReturnExpectedActionResults()
    {
        // Arrange
        var authServiceMock = new Mock<ITelegramAuthService>();
        var controller = new TelegramAuthController(authServiceMock.Object);
        var requestId = Guid.NewGuid();

        var initResponse = new TelegramAuthResponse(requestId, "https://t.me/bot?start=1", 300);
        authServiceMock.Setup(s => s.InitAsync(It.IsAny<CancellationToken>())).ReturnsAsync(initResponse);

        var statusResponse = new TelegramAuthStatusResponse("Pending");
        authServiceMock.Setup(s => s.GetStatusAsync(requestId, It.IsAny<CancellationToken>())).ReturnsAsync(statusResponse);
        var missingId = Guid.NewGuid();
        authServiceMock.Setup(s => s.GetStatusAsync(missingId, It.IsAny<CancellationToken>())).ReturnsAsync((TelegramAuthStatusResponse?)null);

        var verifyOkReq = new VerifyTelegramAuthRequest(requestId, "482913");
        var verifyResp = new VerifyTelegramAuthResponse("jwt", "refresh", true, new UserDto(Guid.NewGuid(), "ivan", "User"));
        authServiceMock.Setup(s => s.VerifyAuthAsync(verifyOkReq, It.IsAny<CancellationToken>())).ReturnsAsync((verifyResp, null));

        var verifyFailReq = new VerifyTelegramAuthRequest(requestId, "000000");
        authServiceMock.Setup(s => s.VerifyAuthAsync(verifyFailReq, It.IsAny<CancellationToken>())).ReturnsAsync((null, "Невірний код"));

        var refreshOkReq = new RefreshTokenRequest("valid");
        var refreshResp = new RefreshTokenResponse("new-jwt", "new-refresh");
        authServiceMock.Setup(s => s.RefreshTokenAsync(refreshOkReq, It.IsAny<CancellationToken>())).ReturnsAsync((refreshResp, null));

        var refreshFailReq = new RefreshTokenRequest("invalid");
        authServiceMock.Setup(s => s.RefreshTokenAsync(refreshFailReq, It.IsAny<CancellationToken>())).ReturnsAsync((null, "Недійсний токен"));

        // Act & Assert
        Assert.IsType<OkObjectResult>(await controller.Init());
        Assert.IsType<OkObjectResult>(await controller.GetStatus(requestId));
        Assert.IsType<NotFoundObjectResult>(await controller.GetStatus(missingId));
        Assert.IsType<OkObjectResult>(await controller.VerifyAuth(verifyOkReq));
        Assert.IsType<BadRequestObjectResult>(await controller.VerifyAuth(verifyFailReq));
        Assert.IsType<OkObjectResult>(await controller.Refresh(refreshOkReq));
        Assert.IsType<UnauthorizedObjectResult>(await controller.Refresh(refreshFailReq));
    }

    [Fact]
    public async Task TelegramAuthController_Logout_ReturnsUnauthorizedBadRequestAndOkByClaimAndResult()
    {
        // Arrange
        var authServiceMock = new Mock<ITelegramAuthService>();
        var controller = new TelegramAuthController(authServiceMock.Object)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };

        // Act (missing NameIdentifier claim)
        var unauthorized = await controller.Logout(new LogoutRequest("raw-token"));

        // Assert
        Assert.IsType<UnauthorizedResult>(unauthorized);

        // Arrange (valid userId claim)
        var userId = Guid.NewGuid();
        controller.ControllerContext.HttpContext.User = new ClaimsPrincipal(
            new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId.ToString())], "TestAuth"));

        authServiceMock.Setup(s => s.LogoutAsync(userId, "bad", It.IsAny<CancellationToken>())).ReturnsAsync(false);
        authServiceMock.Setup(s => s.LogoutAsync(userId, "good", It.IsAny<CancellationToken>())).ReturnsAsync(true);

        // Act & Assert
        Assert.IsType<BadRequestObjectResult>(await controller.Logout(new LogoutRequest("bad")));
        Assert.IsType<OkObjectResult>(await controller.Logout(new LogoutRequest("good")));
    }
}
