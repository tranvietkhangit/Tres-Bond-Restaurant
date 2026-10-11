using Microsoft.AspNetCore.Mvc;
using MVC_Restaurant.Models;
using System.Collections.Generic;
using System.Linq;

namespace MVC_Restaurant.Controllers
{
    public class MenusController : Controller
    {
        public IActionResult Index()
        {
            return View();
        }

        public IActionResult Details(int id)
        {
            var menuItems = new List<MenuDetailViewModel>
            {
                new()
                {
                    Id = 1,
                    Name = "Salad rau xanh",
                    Category = "Khai vị",
                    Description = "Rau xanh tươi mát kết hợp cùng sốt đặc trưng của nhà hàng.",
                    Price = 125000,
                    ImageUrl = "https://images.unsplash.com/photo-1512621776951-a57141f2eefd?auto=format&fit=crop&w=1200&q=85",
                    Ingredients = "Rau xà lách, cà chua bi, dưa leo, dầu ô liu và sốt salad.",
                    Allergens = "Sốt salad có thể chứa mù tạt hoặc thành phần từ sữa. Vui lòng xác nhận với nhà hàng.",
                    IsAvailable = true
                },
                new()
                {
                    Id = 2,
                    Name = "Bò áp chảo",
                    Category = "Món chính",
                    Description = "Thịt bò áp chảo đậm vị, dùng kèm rau củ và nước sốt tinh tế.",
                    Price = 385000,
                    ImageUrl = "https://images.unsplash.com/photo-1546833999-b9f581a1996d?auto=format&fit=crop&w=1200&q=85",
                    Ingredients = "Thịt bò, khoai tây, rau củ theo mùa, bơ và nước sốt.",
                    Allergens = "Có thể chứa sữa do sử dụng bơ hoặc nước sốt. Hãy xác nhận thành phần khi gọi món.",
                    IsAvailable = true
                },
                new()
                {
                    Id = 3,
                    Name = "Mì Ý sốt kem",
                    Category = "Món chính",
                    Description = "Mì Ý kết hợp cùng sốt kem béo nhẹ và thảo mộc thơm dịu.",
                    Price = 195000,
                    ImageUrl = "https://images.unsplash.com/photo-1473093295043-cdd812d0e601?auto=format&fit=crop&w=1200&q=85",
                    Ingredients = "Mì Ý, kem sữa, phô mai, tỏi và thảo mộc.",
                    Allergens = "Chứa lúa mì và sữa; có thể chứa trứng tùy loại mì được sử dụng.",
                    IsAvailable = true
                },
                new()
                {
                    Id = 4,
                    Name = "Bánh ngọt",
                    Category = "Tráng miệng",
                    Description = "Bánh mềm mịn với vị ngọt hài hòa, phù hợp để kết thúc bữa ăn.",
                    Price = 95000,
                    ImageUrl = "https://images.unsplash.com/photo-1578985545062-69928b1d9587?auto=format&fit=crop&w=1200&q=85",
                    Ingredients = "Bột mì, trứng, đường, bơ và kem trang trí.",
                    Allergens = "Có thể chứa lúa mì, trứng, sữa và các loại hạt tùy công thức.",
                    IsAvailable = true
                },
                new()
                {
                    Id = 5,
                    Name = "Trà trái cây",
                    Category = "Đồ uống",
                    Description = "Hương trà thanh nhẹ kết hợp cùng vị trái cây tươi mát.",
                    Price = 75000,
                    ImageUrl = "https://images.unsplash.com/photo-1556679343-c7306c1976bc?auto=format&fit=crop&w=1200&q=85",
                    Ingredients = "Trà, trái cây tươi, nước và si-rô tùy công thức.",
                    Allergens = "Thành phần có thể thay đổi theo loại si-rô và nguyên liệu sử dụng. Vui lòng xác nhận với nhà hàng.",
                    IsAvailable = true
                },
                new()
                {
                    Id = 6,
                    Name = "Súp kem nấm",
                    Category = "Khai vị",
                    Description = "Súp nấm sánh mịn với hương vị nhẹ nhàng và ấm áp.",
                    Price = 110000,
                    ImageUrl = "https://images.unsplash.com/photo-1547592166-23ac45744acd?auto=format&fit=crop&w=1200&q=85",
                    Ingredients = "Nấm, kem sữa, hành tây, nước dùng và gia vị.",
                    Allergens = "Có chứa sữa nếu sử dụng kem sữa; thành phần nước dùng cần được xác nhận.",
                    IsAvailable = true
                }
            };

            var item = menuItems.FirstOrDefault(x => x.Id == id);

            if (item == null)
            {
                return NotFound();
            }

            return View(item);
        }
    }
}