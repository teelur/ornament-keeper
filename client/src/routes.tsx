import { createBrowserRouter, Outlet, ScrollRestoration } from "react-router";
import { AddPage } from "./pages/AddPage";
import { EditPage } from "./pages/EditPage";
import { HomePage } from "./pages/HomePage";
import { NotFoundPage } from "./pages/NotFoundPage";
import { OrnamentPage } from "./pages/OrnamentPage";
import { UsersPage } from "./pages/UsersPage";

function Layout() {
  return (
    <>
      <Outlet />
      <ScrollRestoration />
    </>
  );
}

export const createAppRouter = () =>
  createBrowserRouter([
    {
      element: <Layout />,
      children: [
        { path: "/", element: <HomePage /> },
        { path: "/add", element: <AddPage /> },
        { path: "/ornaments/:id", element: <OrnamentPage /> },
        { path: "/ornaments/:id/edit", element: <EditPage /> },
        { path: "/users", element: <UsersPage /> },
        { path: "*", element: <NotFoundPage /> },
      ],
    },
  ]);
